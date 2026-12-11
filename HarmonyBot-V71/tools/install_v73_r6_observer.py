#!/usr/bin/env python3
"""Install shared observation hooks only into an isolated build source copy."""
from pathlib import Path
import sys


def install(project):
    source = project / "src/Architecture/HarmonyBotV71.ProtectedCore.cs"
    text = source.read_text(encoding="utf-8-sig")
    replacements = (
        ("        protected override void OnTick()\n        {",
         "        protected override void OnTick()\n        {\n            R6ObserveTick();"),
        ("        protected override void OnBar()\n        {",
         "        protected override void OnBar()\n        {\n            R6ObserveBars();"),
        ("        protected override void OnStop()\n        {",
         "        protected override void OnStop()\n        {\n            R6Summarize();"),
        ("            _londonTz = ResolveTimeZone", "            R6ObserveBars();\n            _londonTz = ResolveTimeZone"),
    )
    for before, after in replacements:
        if text.count(before) != 1:
            raise ValueError("R6 observation anchor mismatch")
        text = text.replace(before, after, 1)
    target = source.with_name("HarmonyBotV71.R6Observer.cs")
    if target.exists():
        raise ValueError("R6 observation already installed")
    target.write_text(Path(__file__).with_name("V73R6Observer.cs.txt").read_text())
    source.write_text(text)


if __name__ == "__main__":
    install(Path(sys.argv[1]))
