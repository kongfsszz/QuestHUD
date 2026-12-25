# 连接本机 Codex

桌面浮窗和命令行可独立使用。可选的 MCP 适配器让支持本机 stdio MCP 的客户端读取和更新当前任务簿。需要 Python 3.10 或更新版本，只使用标准库。

## 自动注册

完整解压 [Windows 便携包](https://github.com/kongfsszz/QuestHUD/releases/latest/download/QuestHUD-Windows.zip) 后，双击 `连接Codex.cmd`。脚本会检查是否已有同名服务，未注册时显示将要使用的路径。输入 Y 后调用本机 Codex CLI 添加服务。它不会修改你的任务日志偏好或覆盖已有服务。

连接成功后重新打开 Codex 或新建对话。若要停止联动，可在 PowerShell 中运行 `codex mcp remove questhud`。该命令移除这台机器的服务注册，任务簿保留在原目录。

## 手动接入

也可以在解压目录打开 PowerShell，确认没有同名服务后运行以下命令。

```powershell
$pythonPath = python -c "import sys; print(sys.executable)"
$bridgePath = (Resolve-Path -LiteralPath '.\bridge\quest_mcp.py').Path
codex mcp add questhud -- $pythonPath -I -B $bridgePath
codex mcp get questhud
```

如果使用其他 MCP 客户端，选择本地 stdio。命令填 Python 的完整路径，参数依次填 `-I`、`-B`、`quest_mcp.py` 的绝对路径。将要交给工具的工作目录应允许写入自己的任务文件。

## 可选的自动记录偏好

要让新任务默认显示进度，可按需把下面这段追加到自己的 Codex 指令，保留原有内容。

> 处理多步骤任务时，先用 quest_list 核对已有目标。新任务用 quest_add 添加简明的目标和步骤，已有任务用 quest_append 补充步骤。只关联当前对话明确创建的目标。每完成并核验一步就用 quest_set 标记，需我执行的步骤等我确认。聊天、简单问答和明确不记录的工作跳过。说“这个窗口先停”时暂停本对话的任务读写，直到我要求恢复。创建任务时可把本次 PowerShell 的有效 CODEX_THREAD_ID 传给 thread_id，取不到就省略。不要记录凭据、完整聊天或隐私内容。

默认与悬浮窗共用项目下的 `data\board.json`。若自定义 `QUESTHUD_DATA_DIR`，请为两端设置相同的绝对目录。脚本无需手动常驻，也不开放网络端口。客户端调用读取工具时，会收到当前清单的内容，含已绑定的来源对话编号。已关闭的任务保留在本地归档中。

连接后可在已启用工具的对话里这样说

> 用 QuestHUD 跟踪这次组会准备，把它拆成提纲、幻灯片和演练。先检查是否已有该目标。你每完成并核验一步，就帮我勾选。需要我亲自演练的那一步等我确认。

## 回到任务的来源对话

点击浮窗中的任务标题先展开步骤，再点 **回到 Codex 对话**。只有确定了来源的任务才会显示这一入口。没有来源时，可以点 **关联 Codex 对话**，粘贴本机 Codex 的对话链接或对话编号。

创建任务时，`quest_add` 和 `quest_put` 接受可选字段 `thread_id`。请从当前 Codex 会话的 PowerShell 读取 `$env:CODEX_THREAD_ID`，将实际 ID 传入该字段。只接受非空 UUID，格式为 8-4-4-4-12 的十六进制字符，不能直接传网址。取不到编号时省略此字段。

适配器优先使用本次调用显式传入的编号。未传时，仅使用客户端在本次请求 `params._meta` 中提供的有效 `threadId` 或 `thread_id`。两个编号冲突时不自动关联。共享服务启动时的环境不会被用来推断来源。修改已有目标时会保留其来源，若提交不同来源，命令会拒绝改写。

更新脚本后，仍使用旧工具列表的客户端需要重新加载服务，才能传入可选参数。核对旧任务的来源后也可以用 `quest.exe link <目标编号> <对话编号>` 补上关联。

## 工具

| 工具 | 输入示例 | 效果 |
| --- | --- | --- |
| `quest_list` | `{}` | 读取所有任务及其 ID |
| `quest_add` | `{"title":"写报告","steps":["核对数据","检查图表"]}` | 新增目标和步骤，自动生成 ID |
| `quest_append` | `{"quest_id":"notes","title":"整理附录"}` | 保留进度并补一个小目标 |
| `quest_put` | `{"id":"notes","title":"整理实验笔记","steps":[{"id":"units","title":"核对单位","done":false}]}` | 新建目标。同 ID 会整组覆盖，未列出的步骤将被移除 |
| `quest_set` | `{"quest_id":"notes","step_id":"units","done":true}` | 单步勾选，传 `false` 可撤销 |

最多 50 个大目标，每个目标 1 到 50 步。ID 区分大小写，限 1 到 64 位英文字母、数字、下划线或短横线。标题去掉首尾空格后限 1 到 80 个 UTF-16 单元，不能含控制字符。只改完成状态请使用 `quest_set`。

## 精简返回

日常跟踪推荐给每次调用传 `compact:true`，减少重复回传的文字和步骤。省略该参数或传 `false` 时保留完整返回。适配器在本地筛选和精简结果，任务板、浮窗和命令行格式保持不变。

| 操作 | 精简结果 |
| --- | --- |
| `quest_list` | 每个目标只列出 `id`、`title` 和 `progress` |
| `quest_add`、`quest_put` | 目标 `id`、按输入顺序排列的 `step_ids`，已有来源时附 `thread_id` |
| `quest_append` | 新步骤的 `step_id` |
| `quest_set` | 例如 `{"ok":true,"done":true,"progress":"2/4"}`。撤销成功时 `done` 为 `false` |

`quest_list` 可按 `thread_id` 筛选来源，按 `quest_id` 精确查找目标，两个条件同时传入时取交集。给出 `quest_id` 并省略 `compact` 就能核对单个目标的全部步骤及来源。无参调用仍可取回完整任务板。

精简查询未给出筛选条件时，优先使用本次请求中有效的 `_meta` 对话编号。无有效来源时会返回全板摘要并标注 `"scope":"all"`。此时请先核实目标编号，不要凭相似标题认领其他对话的任务。若写入报错，请先核对现状再决定是否重试。

## 测试

在项目目录运行 `python -B .\bridge\test_bridge.py -v`。可将环境变量 `QUESTHUD_CLI` 指向待测 CLI。测试将 CLI 与脚本复制到临时目录，在单独的测试任务板上验证初始化、工具发现、写入、读取、勾选、撤销、来源隔离和错误处理。
