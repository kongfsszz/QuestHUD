"""Run with python tests/test_store.py after building quest.exe.

For another build, set QUESTHUD_CLI to the executable's absolute path.
Each test runs in a fresh private board directory underneath build/.
"""

import json
import os
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import subprocess
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[1]
CLI = Path(os.environ.get("QUESTHUD_CLI", ROOT / "quest.exe"))
THREAD = "10000000-0000-4000-a000-000000000001"
ANOTHER = "10000000-0000-4000-a000-000000000002"


def sample():
    return {
        "Id": "experiment-1",
        "Title": "复核实验参数 • 第 1 轮",
        "Steps": [
            {"Id": "step_1", "Title": "速率 > 10 Gb/s", "Done": True},
            {"Id": "step_2", "Title": "对比 α、β 与 🌟", "Done": False},
        ],
    }


class StoreTests(unittest.TestCase):
    def setUp(self):
        build = ROOT / "build"
        build.mkdir(exist_ok=True)
        folder = tempfile.TemporaryDirectory(prefix="任务测试-", dir=build)
        self.addCleanup(folder.cleanup)
        self.env = dict(os.environ, QUESTHUD_DATA_DIR=folder.name)
        self.env.pop("CODEX_THREAD_ID", None)
        self.path = Path(folder.name) / "board.json"

    def call(self, *args, payload=None, fail=False):
        data = json.dumps(payload, ensure_ascii=False).encode() if isinstance(payload, dict) else payload
        proc = subprocess.run([str(CLI), *args], input=data, capture_output=True, timeout=20,
                              env=self.env, creationflags=subprocess.CREATE_NO_WINDOW)
        if fail:
            self.assertNotEqual(proc.returncode, 0, proc.stdout)
            self.assertIn("quest:", proc.stderr.decode())
            return
        self.assertEqual(proc.returncode, 0, proc.stderr.decode())
        self.assertEqual(proc.stderr, b"")
        return json.loads(proc.stdout.decode())

    def snapshot(self):
        return self.path.read_bytes(), self.path.stat().st_mtime_ns

    def test_first_list_creates_empty_board(self):
        board = self.call("list")
        self.assertEqual(board, {"Quests": []})
        self.assertEqual(board, json.loads(self.path.read_text("utf-8")))
        before = self.snapshot()
        self.assertEqual(board, self.call("list"))
        self.assertEqual(before, self.snapshot())

    def test_existing_board_preserved_and_toggle(self):
        board = {"Quests": [dict(sample(), Id="paper"), sample()]}
        self.path.write_text(json.dumps(board, ensure_ascii=False), encoding="utf-8")
        before = self.snapshot()
        self.assertEqual(board, self.call("list"))
        self.assertEqual(before, self.snapshot())
        new = self.call("set", "paper", "step_2", "done")
        self.assertTrue(new["Steps"][1]["Done"])
        before = self.snapshot()
        self.assertEqual(new, self.call("set", "paper", "step_2", "done"))
        self.assertEqual(before, self.snapshot())
        self.call("set", "paper", "step_2", "todo")
        self.assertEqual(board, self.call("list"))

    def test_unicode_file_stdin_and_idempotent_replace(self):
        quest = sample()
        path = self.path.parent / "外部任务 单个.json"
        path.write_text(json.dumps(quest, ensure_ascii=False), encoding="utf-8-sig")
        self.assertEqual(quest, self.call("put", str(path)))
        before = self.snapshot()
        self.assertEqual(quest, self.call("put", "-", payload=quest))
        self.assertEqual(before, self.snapshot())
        quest["Title"] = "复核实验参数 • 第二版"
        quest["Steps"] = [{"Id": "revised", "Title": "确认新版参数"}]
        updated = self.call("put", "-", payload=quest)
        quest["Steps"][0]["Done"] = False
        self.assertEqual(quest, updated)
        board = self.call("list")
        self.assertEqual(board, {"Quests": [quest]})

    def test_add_and_append(self):
        added = self.call("add", " 准备答辩 ", "完善图 2", "核对单位")
        self.assertNotIn("ThreadId", added)
        self.assertEqual(added["Title"], "准备答辩")
        self.assertEqual([s["Done"] for s in added["Steps"]], [False, False])
        changed = self.call("append", added["Id"], "演练答辩")
        self.assertEqual(len({s["Id"] for s in changed["Steps"]}), 3)
        self.assertEqual(self.call("list"), {"Quests": [changed]})

    def test_add_uses_valid_source_only_and_put_requires_explicit_source(self):
        self.env["CODEX_THREAD_ID"] = THREAD.upper()
        added = self.call("add", "从对话创建", "第一步")
        self.assertEqual(added["ThreadId"], THREAD)
        self.assertNotIn("ThreadId", self.call("put", "-", payload=sample()))
        self.env["CODEX_THREAD_ID"] = "invalid"
        self.assertNotIn("ThreadId", self.call("add", "没有对话编号", "第一步"))
        self.assertEqual(self.call("append", added["Id"], "继续")["ThreadId"], THREAD)
        self.assertEqual(self.call("set", added["Id"], added["Steps"][0]["Id"], "done")["ThreadId"], THREAD)

    def test_link_legacy_quest_idempotent_and_preserved_by_replacement(self):
        quest = self.call("put", "-", payload=sample())
        linked = dict(quest, ThreadId=THREAD)
        self.assertEqual(self.call("link", quest["Id"], THREAD.upper()), linked)
        before = self.snapshot()
        self.assertEqual(self.call("link", quest["Id"], THREAD), linked)
        self.assertEqual(self.snapshot(), before)
        self.call("link", quest["Id"], ANOTHER, fail=True)
        self.call("put", "-", payload=dict(quest, ThreadId=ANOTHER), fail=True)
        self.assertEqual(self.snapshot(), before)
        quest["Title"] = "只改标题"
        expected = dict(quest, ThreadId=THREAD)
        self.assertEqual(self.call("put", "-", payload=quest), expected)
        self.assertEqual(self.call("list"), {"Quests": [expected]})

    def test_reject_invalid_source_without_writing(self):
        quest = self.call("put", "-", payload=sample())
        before = self.snapshot()
        for source in ["00000000-0000-0000-0000-000000000000", THREAD.replace("-", ""),
                       "codex://threads/" + THREAD, THREAD[:-1] + "z", " " + THREAD]:
            with self.subTest(source=source):
                self.call("link", quest["Id"], source, fail=True)
                self.call("put", "-", payload=dict(quest, ThreadId=source), fail=True)
                self.assertEqual(self.snapshot(), before)

    def test_manual_dismiss_restore_and_keep_source(self):
        quest = self.call("put", "-", payload=dict(sample(), ThreadId=THREAD))
        qid = quest["Id"]
        before = self.snapshot()
        self.call("dismiss", qid, fail=True)
        self.assertEqual(self.snapshot(), before)
        done = self.call("set", qid, "step_2", "done")
        self.assertEqual(self.call("list"), {"Quests": [done]})
        self.assertEqual(self.call("closed"), {"Quests": []})
        self.assertEqual(self.call("dismiss", qid), {"Quests": []})
        self.assertEqual(self.call("list"), {"Quests": []})
        self.assertEqual(self.call("closed"), {"Quests": [done]})
        before = self.snapshot()
        self.call("dismiss", qid, fail=True)
        self.call("put", "-", payload=quest, fail=True)
        self.call("set", qid, "step_2", "todo", fail=True)
        self.assertEqual(self.snapshot(), before)
        other = self.call("add", "另一项", "等待")
        self.assertEqual(self.call("closed"), {"Quests": [done]})
        self.assertEqual(self.call("restore", qid), {"Quests": [other, done]})
        self.assertEqual(self.call("closed"), {"Quests": []})
        self.assertNotIn("Closed", json.loads(self.path.read_bytes()))
        self.assertEqual(self.call("set", qid, "step_2", "todo"), quest)

    def test_completed_history_does_not_take_active_slots(self):
        done = dict(sample(), ThreadId=THREAD)
        done["Steps"][1]["Done"] = True
        active = [dict(sample(), Id=str(i)) for i in range(49)]
        self.path.write_text(json.dumps({"Quests": active + [done]}), encoding="utf-8")
        self.assertEqual(self.call("dismiss", done["Id"]), {"Quests": active})
        self.call("add", "第 50 项", "准备")
        before = self.snapshot()
        self.call("restore", done["Id"], fail=True)
        self.assertEqual(self.snapshot(), before)
        self.assertEqual(self.call("closed"), {"Quests": [done]})

    def test_parallel_dismiss_and_progress_updates(self):
        closed = dict(sample(), ThreadId=THREAD)
        closed["Steps"][1]["Done"] = True
        active = dict(sample(), Id="active", ThreadId=ANOTHER)
        self.path.write_text(json.dumps({"Quests": [closed, active]}), encoding="utf-8")
        with ThreadPoolExecutor(max_workers=2) as pool:
            hide = pool.submit(self.call, "dismiss", closed["Id"])
            progress = pool.submit(self.call, "set", active["Id"], "step_2", "done")
            hide.result()
            updated = progress.result()
        self.assertEqual(self.call("list"), {"Quests": [updated]})
        self.assertEqual(self.call("closed"), {"Quests": [closed]})

    def test_rejected_changes_leave_original_intact(self):
        self.call("put", "-", payload=dict(sample(), Id="paper"))
        before = self.snapshot()
        for args in [("set", "paper", "absent", "done"), ("set", "paper", "step_1", "unknown"),
                     ("append", "absent", "任务"), ("add", "无步骤")]:
            self.call(*args, fail=True)
            self.assertEqual(before, self.snapshot())
        step = sample()["Steps"][0]
        for invalid in [b"not json", b"\xff", {}, {"Id": "a"},
                        dict(sample(), Id="bad id"), dict(sample(), Id="a" * 65),
                        dict(sample(), Steps=[]), dict(sample(), Steps=[step, step]),
                        dict(sample(), Title="分\n行"), dict(sample(), Title="   "),
                        dict(sample(), Title="文" * 81), dict(sample(), Title=3),
                        dict(sample(), Steps=[dict(step, Done="false")]),
                        dict(sample(), Steps=[dict(step, Id=str(i)) for i in range(51)])]:
            self.call("put", "-", payload=invalid, fail=True)
            self.assertEqual(before, self.snapshot())

    def test_broken_board_not_reset(self):
        for raw in [b"{", b"{}", b'{"Quests": [null]}', b'{"Quests":[],"Unknown":0}']:
            self.path.write_bytes(raw)
            before = self.snapshot()
            self.call("list", fail=True)
            self.call("add", "修改", "检查", fail=True)
            self.assertEqual(before, self.snapshot())

    def test_limit(self):
        seed = sample()
        seed["Title"] = "文" * 80
        self.path.write_text(json.dumps({"Quests": [dict(seed, Id=str(i)) for i in range(50)]}),
                             encoding="utf-8")
        self.assertEqual(len(self.call("list")["Quests"]), 50)
        before = self.snapshot()
        self.call("add", "超出上限", "禁止添加", fail=True)
        self.assertEqual(before, self.snapshot())

    def test_parallel_quests_with_same_step_ids(self):
        ids = ["article", "slides", "reading"]
        for qid in ids:
            self.call("put", "-", payload={"Id": qid, "Title": qid, "Steps": [
                {"Id": str(i), "Title": "第 %s 步" % (i + 1), "Done": False} for i in range(6)]})
        with ThreadPoolExecutor(max_workers=6) as pool:
            jobs = [pool.submit(self.call, "set", qid, str(i), "done")
                    for i in range(6) for n, qid in enumerate(ids) if i % 3 == n]
            for job in jobs:
                job.result()
        quests = self.call("list")["Quests"]
        self.assertEqual([q["Id"] for q in quests], ids)
        for n, q in enumerate(quests):
            self.assertEqual([s["Done"] for s in q["Steps"]], [i % 3 == n for i in range(6)])

    def test_concurrent_processes_no_lost_steps(self):
        seed = self.call("put", "-", payload=sample())
        names = ["并发步骤 " + str(i) for i in range(16)]
        with ThreadPoolExecutor(max_workers=8) as pool:
            futures = []
            for name in names:
                futures.append(pool.submit(self.call, "append", seed["Id"], name))
                futures.append(pool.submit(self.call, "list"))
            for future in futures:
                future.result()
        steps = self.call("list")["Quests"][0]["Steps"]
        self.assertEqual(steps[:len(seed["Steps"])], seed["Steps"])
        self.assertCountEqual([s["Title"] for s in steps[len(seed["Steps"]):]], names)
        self.assertFalse(list(self.path.parent.glob("*.tmp")))


if __name__ == "__main__":
    unittest.main(verbosity=2)
