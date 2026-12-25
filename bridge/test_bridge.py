"""Exercise the stdio protocol against a disposable copy of the CLI and board."""

import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

import quest_mcp as bridge


HERE = Path(__file__).resolve().parent
CLI = Path(os.environ.get("QUESTHUD_CLI", bridge.EXE))
A = "12345678-1234-4321-abcd-1234567890ab"
B = "12345678-1234-4321-abcd-1234567890cd"
QUEST = {"id": "bridge-demo", "title": "整理实验笔记 🧭", "steps": [
    {"id": "a", "title": "补记参数", "done": False},
    {"id": "b", "title": "核对单位", "done": True},
]}


def request(rid, method, **params):
    msg = {"jsonrpc": "2.0", "method": method, "params": params}
    if rid is not None:
        msg["id"] = rid
    return msg


def call(rid, name, **args):
    return request(rid, "tools/call", name=name, arguments=args)


def with_meta(rid, name, meta, **args):
    return request(rid, "tools/call", name=name, arguments=args, _meta=meta)


def content(response):
    result = response["result"]
    if result["isError"]:
        raise AssertionError(result)
    return json.loads(result["content"][0]["text"])


class BridgeTest(unittest.TestCase):
    def test_negotiation(self):
        version = "2025-06-18"
        for offered, expected in [(version, version), ("other", bridge.VERSIONS[0])]:
            response = bridge.handle(request(0, "initialize", protocolVersion=offered))
            self.assertEqual(response["result"]["protocolVersion"], expected)
        self.assertIsNone(bridge.handle(request(None, "notifications/initialized")))
        self.assertEqual(bridge.handle(request("a", "other"))["error"]["code"], -32601)
        self.assertEqual(bridge.handle([])["error"]["code"], -32600)

    @patch.object(bridge, "run_cli", side_effect=AssertionError("无效输入不应触发 CLI"))
    def test_validation(self, _run_cli):
        malformed = [
            call(1, "other"), call(2, "quest_list", path="x"),
            call(3, "quest_set", quest_id="a", step_id="b", done=1),
            call(4, "quest_set", quest_id="a", step_id="../x", done=False),
            call(5, "quest_put", **dict(QUEST, steps=[])),
            call(6, "quest_put", **dict(QUEST, steps=QUEST["steps"] * 2)),
            call(7, "quest_put", **dict(QUEST, title="x\ny")),
            call(8, "quest_put", **dict(QUEST, title="🧭" * 41)),
            call(9, "quest_put", **dict(QUEST, steps=[{"id": "b", "title": "test"}])),
            call(10, "quest_add", title="测试", steps=[]),
            call(11, "quest_add", title="测试", steps=["  "]),
            call(12, "quest_append", quest_id="../oops", title="待办"),
            call(13, "quest_add", title="测试", steps=["检查"], thread_id="codex://threads/" + A),
            call(14, "quest_add", title="测试", steps=["检查"], thread_id="00000000-0000-0000-0000-000000000000"),
            call(15, "quest_put", **QUEST, thread_id="bad-id"),
            call(16, "quest_put", **QUEST, thread_id=None),
            call(17, "quest_add", title="缺了步骤", thread_id=A),
            call(18, "quest_append", quest_id="notes", title="检查", thread_id=A),
        ]
        for message in malformed:
            with self.subTest(message=message):
                self.assertEqual(bridge.handle(message)["error"]["code"], -32602)

    def roundtrip(self, messages):
        original = CLI
        self.assertTrue(original.is_file(), "请先构建 quest.exe")
        data = b"{bad}\n" + b"".join(
            (json.dumps(msg, ensure_ascii=False) + "\n").encode("utf-8") for msg in messages)
        with tempfile.TemporaryDirectory(dir=HERE) as sandbox:
            root = Path(sandbox)
            (root / "bridge").mkdir()
            shutil.copyfile(original, root / "quest.exe")
            script = shutil.copyfile(HERE / "quest_mcp.py", root / "bridge" / "quest_mcp.py")
            board = root / "中文测试目录"
            proc = subprocess.run([sys.executable, "-I", "-B", str(script)],
                                  env=dict(os.environ, QUESTHUD_DATA_DIR=str(board), CODEX_THREAD_ID=A),
                                  input=data, capture_output=True, timeout=30, check=True)
            self.assertEqual(proc.stderr, b"")
            self.assertTrue((board / "board.json").is_file())
        first, *replies = [json.loads(line) for line in proc.stdout.splitlines()]
        self.assertEqual(first["error"]["code"], -32700)
        return replies

    def test_thread_isolation(self):
        add = dict(title="整理笔记", steps=["导出记录"])
        replies = self.roundtrip([
            request(0, "tools/list"),
            with_meta(1, "quest_add", {"threadId": B}, **add, thread_id=A.upper()),
            with_meta(2, "quest_add", {"thread_id": B}, **add),
            call(3, "quest_add", **add),
            with_meta(4, "quest_add", {"threadId": A, "thread_id": B}, **add),
            with_meta(5, "quest_add", {"threadId": "bad"}, **add),
            with_meta(6, "quest_put", {"threadId": B}, **QUEST),
            call(7, "quest_put", **QUEST),
            call(8, "quest_put", **QUEST, thread_id=A),
            call(9, "quest_put", **dict(QUEST, id="two"), thread_id=B),
            call(10, "quest_list"),
        ])
        schemas = {tool["name"]: tool["inputSchema"] for tool in replies[0]["result"]["tools"]}
        for name in ("quest_add", "quest_put"):
            self.assertIn("thread_id", schemas[name]["properties"])
            self.assertNotIn("thread_id", schemas[name]["required"])
        self.assertEqual(content(replies[1])["thread_id"], A)
        self.assertEqual(content(replies[2])["thread_id"], B)
        for rid in (3, 4, 5):
            self.assertNotIn("thread_id", content(replies[rid]))
        self.assertEqual(content(replies[6])["thread_id"], B)
        self.assertEqual(content(replies[7])["thread_id"], B)
        self.assertTrue(replies[8]["result"]["isError"])
        self.assertEqual(content(replies[9])["thread_id"], B)
        self.assertEqual([q.get("thread_id") for q in content(replies[10])["quests"]],
                         [A, B, None, None, None, B, B])

    def test_cli_roundtrip(self):
        step = {"quest_id": QUEST["id"], "step_id": "a", "done": True}
        replies = self.roundtrip([
            request(0, "initialize", protocolVersion="2025-11-25"),
            request(None, "notifications/initialized"), request(1, "tools/list"),
            call(2, "quest_put", **QUEST), call(3, "quest_put", **QUEST),
            call(4, "quest_set", **step), call(5, "quest_set", **step),
            call(6, "quest_list"), call(7, "quest_set", **dict(step, done=False)),
            call(8, "quest_set", **dict(step, step_id="missing")), request(9, "ping"),
            call(10, "quest_add", title="聊天里新建", steps=["准备内容", "制作图表"]),
            call(11, "quest_append", quest_id=QUEST["id"], title="加入附录"),
            call(12, "quest_list"),
        ])
        self.assertEqual([x["id"] for x in replies], list(range(13)))
        self.assertEqual([t["name"] for t in replies[1]["result"]["tools"]],
                         ["quest_list", "quest_add", "quest_append", "quest_put", "quest_set"])
        self.assertEqual(content(replies[2]), QUEST)
        self.assertEqual(content(replies[3]), QUEST)
        self.assertTrue(all(s["done"] for s in content(replies[4])["steps"]))
        self.assertEqual(content(replies[5]), content(replies[4]))
        items = [q for q in content(replies[6])["quests"] if q["id"] == QUEST["id"]]
        self.assertEqual(items, [content(replies[5])])
        self.assertEqual(content(replies[7]), QUEST)
        self.assertTrue(replies[8]["result"]["isError"])
        self.assertEqual(replies[9]["result"], {})
        added = content(replies[10])
        self.assertEqual([s["title"] for s in added["steps"]], ["准备内容", "制作图表"])
        self.assertEqual(len({s["id"] for s in added["steps"]}), 2)
        self.assertFalse(any(s["done"] for s in added["steps"]))
        extended = content(replies[11])
        self.assertEqual(extended["steps"][:-1], QUEST["steps"])
        self.assertEqual(extended["steps"][-1]["title"], "加入附录")
        self.assertIn(added, content(replies[12])["quests"])


if __name__ == "__main__":
    unittest.main()
