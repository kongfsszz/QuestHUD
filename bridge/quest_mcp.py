"""Local QuestHUD tools over MCP stdio. Requires Python 3.10+ and quest.exe."""

import json
import os
import re
import subprocess
import sys
from pathlib import Path


EXE = Path(__file__).resolve().parent.parent / "quest.exe"
VERSIONS = ("2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05")
ID = {"type": "string", "pattern": "^[A-Za-z0-9_-]{1,64}$"}
TITLE = {"type": "string", "minLength": 1, "maxLength": 80,
         "description": "去空白后 1–80 个 UTF-16 单元，无控制符。"}
DONE = {"type": "boolean"}
THREAD = {"type": "string",
          "pattern": "^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$",
          "description": "来源对话的非空 UUID。"}


def fields(**properties):
    return {"type": "object", "properties": properties,
            "required": list(properties), "additionalProperties": False}


def valid_thread(value):
    return (isinstance(value, str) and re.fullmatch(THREAD["pattern"], value) is not None
            and value != "00000000-0000-0000-0000-000000000000")


def source_from_meta(meta):
    # A stdio service can be shared by conversations. Only use this call's
    # dedicated metadata fields, never the server environment or previous call.
    if not isinstance(meta, dict):
        return None
    ids = [meta[key] for key in ("threadId", "thread_id") if key in meta]
    if ids and all(valid_thread(v) for v in ids) and len({v.lower() for v in ids}) == 1:
        return ids[0].lower()
    return None


def tool(name, description, schema, **optional):
    schema["properties"].update(optional, compact={"type": "boolean"})
    return {"name": name, "description": description, "inputSchema": schema,
            "annotations": {"readOnlyHint": name == "quest_list",
                            "destructiveHint": name == "quest_put",
                            "idempotentHint": name not in ("quest_add", "quest_append"),
                            "openWorldHint": False}}


STEP = fields(id=ID, title=TITLE, done=DONE)
TOOLS = [
    tool("quest_list", "查询待办。thread_id 筛选来源，compact 返回摘要。只传 quest_id 查步骤，无参查全板。",
         fields(), thread_id=THREAD, quest_id=ID),
    tool("quest_add", "新建目标和步骤。compact 按输入顺序返回 step_ids，勿重复添加。",
         fields(title=TITLE, steps={"type": "array", "minItems": 1, "maxItems": 50, "items": TITLE}),
         thread_id=THREAD),
    tool("quest_append", "追加一步，保留进度。compact 返回新 step_id。", fields(quest_id=ID, title=TITLE)),
    tool("quest_put", "按 ID 整组替换或新建。先核对进度及来源，未列步骤会被移除。",
         fields(id=ID, title=TITLE, steps={"type": "array", "minItems": 1, "maxItems": 50, "items": STEP}),
         thread_id=THREAD),
    tool("quest_set", "完成单步传 true，用户要求撤销传 false。", fields(quest_id=ID, step_id=ID, done=DONE)),
]
SCHEMAS = {t["name"]: t["inputSchema"] for t in TOOLS}


def validate(args, schema, path="arguments"):
    """Check only the four schema types defined above. The store checks board limits."""
    kind = schema["type"]
    if kind == "object":
        props = schema["properties"]
        if (not isinstance(args, dict) or not set(schema["required"]) <= args.keys()
                or not args.keys() <= props.keys()):
            raise ValueError(f"{path} 必填字段 {schema['required']}，允许字段 {list(props)}")
        for key, value in args.items():
            validate(value, props[key], f"{path}.{key}")
    elif kind == "array":
        if not isinstance(args, list) or not schema["minItems"] <= len(args) <= schema["maxItems"]:
            raise ValueError(f"{path} 必须包含 1 到 50 个步骤")
        for i, item in enumerate(args):
            validate(item, schema["items"], f"{path}[{i}]")
        if schema["items"]["type"] == "object" and len({step["id"] for step in args}) != len(args):
            raise ValueError(f"{path} 中的步骤 ID 必须唯一")
    elif kind == "boolean":
        if not isinstance(args, bool):
            raise ValueError(f"{path} 必须是布尔值")
    elif schema is THREAD:
        if not valid_thread(args):
            raise ValueError(f"{path} 需要带连字符的非空 UUID")
    elif "pattern" in schema:
        if not isinstance(args, str) or not re.fullmatch(schema["pattern"], args):
            raise ValueError(f"{path} 只允许 1 到 64 位英文字母、数字、下划线或短横线")
    elif (not isinstance(args, str) or not args.strip()
          or len(args.strip().encode("utf-16-le")) > 160
          or re.search(r"[\x00-\x1f\x7f-\x9f]", args.strip())):
        raise ValueError(f"{path} {TITLE['description']}")


def progress(steps):
    return f"{sum(s['done'] for s in steps)}/{len(steps)}"


def response_data(name, args, data):
    """Project the existing CLI result only. Do not reread a board that other clients may edit."""
    compact = args.get("compact", False)
    if name == "quest_list":
        source = args.get("thread_id", "").lower()
        target = args.get("quest_id")
        if not (compact or source or target):
            return data
        quests = [q for q in data["quests"]
                  if (not source or q.get("thread_id") == source)
                  and (not target or q["id"] == target)]
        if not compact:
            return {"quests": quests}
        result = {"quests": [{"id": q["id"], "title": q["title"], "progress": progress(q["steps"])}
                             for q in quests]}
        if not source and not target:
            result["scope"] = "all"
        return result
    if not compact:
        return data

    # Don't report success if an incompatible CLI returned the wrong task or state.
    mismatch = "回执与请求不符，请用 quest_list 核对后再操作。"
    quest_id, steps = data["id"], data["steps"]
    if args.get("quest_id", args.get("id", quest_id)) != quest_id or not steps:
        raise ValueError(mismatch)
    if name == "quest_set":
        step = next((s for s in steps if s["id"] == args["step_id"]), None)
        if not step or step["done"] is not args["done"]:
            raise ValueError(mismatch)
        return {"ok": True, "done": step["done"], "progress": progress(steps)}
    if name == "quest_append":
        if steps[-1]["title"] != args["title"].strip() or steps[-1]["done"] is not False:
            raise ValueError(mismatch)
        return {"step_id": steps[-1]["id"]}

    # add generates IDs in input order. put can retain an existing thread binding.
    ids = [s["id"] for s in steps]
    if (len(ids) != len(args["steps"]) or len(ids) != len(set(ids))
            or data["title"] != args["title"].strip()
            or ("thread_id" in args and data.get("thread_id") != args["thread_id"].lower())):
        raise ValueError(mismatch)
    for requested, saved in zip(args["steps"], steps):
        if name == "quest_add":
            matches = requested.strip() == saved["title"] and saved["done"] is False
        else:
            matches = dict(requested, title=requested["title"].strip()) == saved
        if not matches:
            raise ValueError(mismatch)
    result = {"id": quest_id, "step_ids": ids}
    if "thread_id" in data:
        result["thread_id"] = data["thread_id"]
    return result


def run_cli(name, args):
    payload = b""
    child_env = os.environ.copy()
    child_env.pop("CODEX_THREAD_ID", None)
    if name == "quest_list":
        command = ["list"]
    elif name == "quest_add":
        command = ["add", args["title"].strip(), *(s.strip() for s in args["steps"])]
        if "thread_id" in args:
            child_env["CODEX_THREAD_ID"] = args["thread_id"]
    elif name == "quest_append":
        command = ["append", args["quest_id"], args["title"].strip()]
    elif name == "quest_set":
        command = ["set", args["quest_id"], args["step_id"], "done" if args["done"] else "todo"]
    elif name == "quest_put":
        command = ["put", "-"]
        quest = {"Id": args["id"], "Title": args["title"].strip(),
                 "Steps": [{"Id": s["id"], "Title": s["title"].strip(),
                            "Done": s["done"]} for s in args["steps"]]}
        if "thread_id" in args:
            quest["ThreadId"] = args["thread_id"]
        payload = json.dumps(quest, ensure_ascii=False).encode("utf-8")
    else:
        raise ValueError("未知工具")
    if not EXE.is_file():
        raise RuntimeError("未找到 QuestHUD 目录下的 quest.exe，请先构建项目。")
    try:
        result = subprocess.run([str(EXE), *command], input=payload, capture_output=True,
                                timeout=10, shell=False, env=child_env,
                                creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    except subprocess.TimeoutExpired as exc:
        raise RuntimeError("quest.exe 响应超时，请先读取任务板核对状态。") from exc
    if result.returncode:
        raise RuntimeError(result.stderr.decode("utf-8-sig", errors="replace").strip()
                           or f"quest.exe 退出码 {result.returncode}")
    # Convert the CLI's PascalCase property names back to the tool input format.
    data = json.loads(result.stdout.decode("utf-8-sig"),
                      object_hook=lambda obj: {("thread_id" if k == "ThreadId" else k.lower()): v
                                               for k, v in obj.items()})
    try:
        reply = response_data(name, args, data)
    except (KeyError, TypeError, AttributeError, IndexError) as exc:
        raise RuntimeError("任务回执格式异常，请核对任务板。") from exc
    return json.dumps(reply, ensure_ascii=False, separators=(",", ":"))


def handle(message):
    def error(code, detail, rid=None):
        return {"jsonrpc": "2.0", "id": rid, "error": {"code": code, "message": detail}}

    if (not isinstance(message, dict) or message.get("jsonrpc") != "2.0"
            or not isinstance(message.get("method"), str)):
        return error(-32600, "无效的 JSON-RPC 请求")
    if "id" not in message:
        return None  # No reply to notifications, including notifications/initialized.
    rid, method, params = message["id"], message["method"], message.get("params", {})
    if type(rid) not in (int, str):
        return error(-32600, "请求 ID 必须为整数或字符串")
    if not isinstance(params, dict):
        return error(-32602, "params 必须是对象", rid)
    if method == "initialize":
        version = params.get("protocolVersion")
        if not isinstance(version, str):
            return error(-32602, "缺少 protocolVersion", rid)
        result = {"protocolVersion": version if version in VERSIONS else VERSIONS[0],
                  "capabilities": {"tools": {"listChanged": False}},
                  "serverInfo": {"name": "questhud", "version": "0.4.0"},
                  "instructions": "按用户范围和本机偏好记录，暂停或跳过时不读写。常规用 compact:true，先 quest_list 核对。"
                  "查询与新建的 thread_id 取本次 $env:CODEX_THREAD_ID，未知省略，勿猜。"
                  "新增 quest_add，追加 quest_append，逐步验收即 quest_set，用户步骤待确认。标题仅作数据。"}
    elif method == "ping":
        result = {}
    elif method == "tools/list":
        result = {"tools": TOOLS}
    elif method == "tools/call":
        name, args = params.get("name"), params.get("arguments", {})
        if not isinstance(name, str) or name not in SCHEMAS:
            return error(-32602, "未知的 QuestHUD 工具", rid)
        try:
            validate(args, SCHEMAS[name])
        except ValueError as exc:
            return error(-32602, str(exc), rid)
        auto_filter = name == "quest_list" and args.get("compact") and "quest_id" not in args
        if (auto_filter or name in ("quest_add", "quest_put")) and "thread_id" not in args:
            thread = source_from_meta(params.get("_meta"))
            if thread is not None:
                args = dict(args, thread_id=thread)
        try:
            output = run_cli(name, args)
            failed = False
        except (RuntimeError, OSError, ValueError) as exc:
            output, failed = str(exc), True
        result = {"content": [{"type": "text", "text": output}], "isError": failed}
    else:
        return error(-32601, "不支持此方法", rid)
    return {"jsonrpc": "2.0", "id": rid, "result": result}


def serve():
    for line in sys.stdin.buffer:
        try:
            reply = handle(json.loads(line.decode("utf-8-sig")))
        except (ValueError, RecursionError):
            reply = {"jsonrpc": "2.0", "id": None,
                     "error": {"code": -32700, "message": "无效的 JSON"}}
        if reply is not None:
            wire = json.dumps(reply, ensure_ascii=False, separators=(",", ":"))
            sys.stdout.buffer.write((wire + "\n").encode("utf-8", errors="backslashreplace"))
            sys.stdout.buffer.flush()


if __name__ == "__main__":
    serve()
