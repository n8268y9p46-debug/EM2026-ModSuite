#!/usr/bin/env python3
"""
EM2026 AI Bridge - MCP stdio adapter & CLI helper.
Connects any MCP-capable AI client (or direct CLI) to the live EM.AiBridgeProbe
HTTP/JSON-RPC server running inside Esports Manager 2026 on 127.0.0.1:27499.

Usage (CLI):
  python em2026_mcp_bridge.py health
  python em2026_mcp_bridge.py snapshot
  python em2026_mcp_bridge.py flush
  python em2026_mcp_bridge.py teams --female
  python em2026_mcp_bridge.py mcp   (runs JSON-RPC MCP stdio server)
"""
import argparse
import configparser
import json
import os
from pathlib import Path
import sys
import urllib.parse
import urllib.request

BASE_URL = os.environ.get("EM2026_BRIDGE_URL", "http://127.0.0.1:27499").rstrip("/")
TOKEN = os.environ.get("EM2026_BRIDGE_TOKEN", "").strip()

_DEFAULT_CFG_CANDIDATES = (
    Path(r"D:\SteamLibrary\steamapps\common\Esports Manager 2026\BepInEx\config\com.esportsmanager.modkit.aibridgeprobe.cfg"),
    Path(r"C:\Program Files (x86)\Steam\steamapps\common\Esports Manager 2026\BepInEx\config\com.esportsmanager.modkit.aibridgeprobe.cfg"),
)


def resolve_token() -> str:
    env_tok = os.environ.get("EM2026_BRIDGE_TOKEN", "").strip() or TOKEN
    if env_tok:
        return env_tok
    candidates = []
    cfg_env = os.environ.get("EM2026_BRIDGE_CFG", "").strip()
    if cfg_env:
        candidates.append(Path(cfg_env))
    candidates.extend(_DEFAULT_CFG_CANDIDATES)
    for cfg_path in candidates:
        if not cfg_path.is_file():
            continue
        try:
            cp = configparser.ConfigParser(interpolation=None)
            cp.read(cfg_path, encoding="utf-8-sig")
            val = cp.get("Bridge", "AuthToken", fallback="").strip()
            if val:
                return val
        except Exception:
            continue
    return ""


def call_bridge(path: str, method: str = "GET", params: dict | None = None):
    url = f"{BASE_URL}{path}"
    if params:
        q = urllib.parse.urlencode({k: v for k, v in params.items() if v is not None})
        if q:
            url += "?" + q
    req = urllib.request.Request(url, method=method)
    tok = resolve_token()
    if tok:
        req.add_header("X-EM-Token", tok)
    with urllib.request.urlopen(req, timeout=15) as resp:
        return json.loads(resp.read().decode("utf-8"))


TOOLS = [
    {"name": "em_health", "description": "Get live Esports Manager 2026 Unity/plugin/locale/hook health.", "inputSchema": {"type": "object", "properties": {}}},
    {"name": "em_snapshot", "description": "Get live game snapshot: date, top 35 VRS rankings, VrsModel parameters, team/player/tournament counts.", "inputSchema": {"type": "object", "properties": {}}},
    {"name": "em_teams", "description": "Query teams in the current save (filter by name/id or femaleOnly).", "inputSchema": {"type": "object", "properties": {"filter": {"type": "string"}, "femaleOnly": {"type": "boolean"}, "limit": {"type": "integer"}}}},
    {"name": "em_tournaments", "description": "Dump all tournament templates and active tournaments with tiers, cities, LogoKeys, and CupIds.", "inputSchema": {"type": "object", "properties": {}}},
    {"name": "em_tactics", "description": "Dump all loaded tactics and strategies with localized descriptions.", "inputSchema": {"type": "object", "properties": {}}},
    {"name": "em_i18n_dump", "description": "Dump Unity StringTable entries (EN vs ZH-Hans), optionally only missing/untranslated.", "inputSchema": {"type": "object", "properties": {"onlyMissing": {"type": "boolean"}}}},
    {"name": "em_i18n_untranslated", "description": "List passively captured untranslated UI TMP_Text entries.", "inputSchema": {"type": "object", "properties": {"limit": {"type": "integer"}}}},
    {"name": "em_i18n_reload", "description": "Hot-reload Chinese localization and VRS text patches in the running game.", "inputSchema": {"type": "object", "properties": {}}},
    {"name": "em_inspect_type", "description": "Read-only reflection inspection of any game type by name.", "inputSchema": {"type": "object", "properties": {"name": {"type": "string"}}, "required": ["name"]}},
    {"name": "em_inspect_ui", "description": "Dump currently visible TMP_Text hierarchy paths and strings.", "inputSchema": {"type": "object", "properties": {"max": {"type": "integer"}}}},
    {"name": "em_probe_events", "description": "Get recent auto-collected game lifecycle probe events.", "inputSchema": {"type": "object", "properties": {"limit": {"type": "integer"}}}},
    {"name": "em_probe_flush", "description": "Flush snapshot, tactics, tournaments, and untranslated UI dumps to disk.", "inputSchema": {"type": "object", "properties": {}}},
]


def invoke_tool(name: str, args: dict):
    mapping = {
        "em_health": ("/health", "GET", None),
        "em_snapshot": ("/snapshot", "GET", None),
        "em_teams": ("/teams", "GET", args),
        "em_tournaments": ("/tournaments", "GET", None),
        "em_tactics": ("/tactics", "GET", None),
        "em_i18n_dump": ("/i18n/dump", "GET", args),
        "em_i18n_untranslated": ("/i18n/untranslated", "GET", args),
        "em_i18n_reload": ("/i18n/reload", "POST", None),
        "em_inspect_type": ("/inspect/type", "GET", args),
        "em_inspect_ui": ("/inspect/ui", "GET", args),
        "em_probe_events": ("/probe/events", "GET", args),
        "em_probe_flush": ("/probe/flush", "POST", None),
    }
    if name not in mapping:
        raise ValueError(f"Unknown tool: {name}")
    path, method, params = mapping[name]
    return call_bridge(path, method=method, params=params)


def run_mcp_stdio():
    for raw in sys.stdin:
        raw = raw.strip()
        if not raw:
            continue
        try:
            req = json.loads(raw)
        except json.JSONDecodeError as exc:
            out = {"jsonrpc": "2.0", "id": None, "error": {"code": -32700, "message": f"Parse error: {exc}"}}
            sys.stdout.write(json.dumps(out, ensure_ascii=False) + "\n")
            sys.stdout.flush()
            continue
        if not isinstance(req, dict):
            out = {"jsonrpc": "2.0", "id": None, "error": {"code": -32600, "message": "Invalid Request"}}
            sys.stdout.write(json.dumps(out, ensure_ascii=False) + "\n")
            sys.stdout.flush()
            continue
        if "id" not in req:
            continue
        rid = req.get("id")
        method = req.get("method", "")
        params = req.get("params") or {}
        try:
            if method == "initialize":
                res = {"protocolVersion": "2024-11-05", "capabilities": {"tools": {}}, "serverInfo": {"name": "em2026-ai-bridge", "version": "1.0.0"}}
            elif method == "tools/list":
                res = {"tools": TOOLS}
            elif method == "tools/call":
                data = invoke_tool(params["name"], params.get("arguments") or {})
                res = {"content": [{"type": "text", "text": json.dumps(data, ensure_ascii=False, indent=2)}]}
            else:
                res = {}
            out = {"jsonrpc": "2.0", "id": rid, "result": res}
        except Exception as exc:
            out = {"jsonrpc": "2.0", "id": rid, "error": {"code": -32000, "message": str(exc)}}
        sys.stdout.write(json.dumps(out, ensure_ascii=False) + "\n")
        sys.stdout.flush()


def main():
    p = argparse.ArgumentParser(description="EM2026 AI Bridge CLI / MCP adapter")
    p.add_argument("cmd", choices=["health", "snapshot", "teams", "tournaments", "tactics", "i18n", "untranslated", "reload", "events", "flush", "inspect", "mcp"])
    p.add_argument("--filter", default=None)
    p.add_argument("--female", action="store_true")
    p.add_argument("--name", default=None)
    p.add_argument("--only-missing", action="store_true")
    a = p.parse_args()

    if a.cmd == "mcp":
        run_mcp_stdio()
        return

    route_map = {
        "health": ("/health", "GET", None),
        "snapshot": ("/snapshot", "GET", None),
        "teams": ("/teams", "GET", {"filter": a.filter, "femaleOnly": "true" if a.female else None}),
        "tournaments": ("/tournaments", "GET", None),
        "tactics": ("/tactics", "GET", None),
        "i18n": ("/i18n/dump", "GET", {"onlyMissing": "true" if a.only_missing else None}),
        "untranslated": ("/i18n/untranslated", "GET", None),
        "reload": ("/i18n/reload", "POST", None),
        "events": ("/probe/events", "GET", None),
        "flush": ("/probe/flush", "POST", None),
        "inspect": ("/inspect/type", "GET", {"name": a.name}),
    }
    path, method, params = route_map[a.cmd]
    print(json.dumps(call_bridge(path, method=method, params=params), ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
