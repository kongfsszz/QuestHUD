"""Register the opt-in QuestHUD stdio server with a local Codex CLI."""
import json
from pathlib import Path
import shutil
import subprocess
import sys


def main():
    if sys.version_info < (3, 10):
        raise SystemExit("请安装 Python 3.10 或更新版本。")
    service = Path(__file__).resolve().with_name("quest_mcp.py")
    if not service.is_file() or not (service.parent.parent / "quest.exe").is_file():
        raise SystemExit("未找到本机适配器或 quest.exe，请完整解压 Windows 便携包。")
    cli = shutil.which("codex.exe") or shutil.which("codex.cmd")
    if not cli:
        raise SystemExit("未找到 Codex CLI。请先安装，或按照 bridge/README.md 手动接入。")
    if cli.lower().endswith(".cmd") and any(ch in (str(service)+sys.executable+cli) for ch in '%!&|^<>"'):
        raise SystemExit("当前目录含命令行特殊字符，请改用手动接入。")

    def registered():
        result = subprocess.run([cli, "mcp", "list", "--json"], capture_output=True, timeout=30)
        if result.returncode:
            raise SystemExit("无法读取 Codex MCP 列表，未继续操作。请检查 CLI。")
        entries = json.loads(result.stdout)
        if not isinstance(entries, list):
            raise SystemExit("无法识别本机 Codex 配置，未继续操作。")
        return next((s for s in entries if s["name"] == "questhud"), None)

    existing = registered()
    if existing is not None:
        print("已存在 questhud 服务，未覆盖。请用 codex mcp get questhud 检查路径。")
        return
    print("将为本机 Codex 注册 questhud，本机工具可以读取和更新此目录的任务簿。")
    print("服务脚本", service)
    if input("输入 Y 继续，直接回车退出 > ").strip().lower() != "y":
        print("已取消。")
        return
    subprocess.run([cli, "mcp", "add", "questhud", "--", sys.executable, "-I", "-B", str(service)],
                   check=True, timeout=45)
    item = registered()
    if not item or str(service) not in item.get("transport", {}).get("args", []):
        raise SystemExit("注册结果未能核实。请用 codex mcp get questhud 检查。")
    print("接入已完成。请重新打开 Codex 或新建对话，试说“用 QuestHUD 跟踪这个任务”。")


if __name__ == "__main__":
    try:
        main()
    except (ValueError, KeyError, OSError, subprocess.SubprocessError):
        raise SystemExit("接入未完成。请核对 Python 与 Codex CLI，或按 bridge/README.md 手动接入。")
