"""Refresh the offline demo from the distributed module and synthetic models."""
from pathlib import Path
import json
import sys

ROOT = Path(__file__).resolve().parents[1]
DEMO = ROOT / "try.html"
START = "// BEGIN EMBEDDED RUNTIME AND EXAMPLES\n"
END = "// END EMBEDDED RUNTIME AND EXAMPLES\n"


def build():
    template = DEMO.read_text(encoding="utf-8")
    before, remainder = template.split(START)
    _, after = remainder.split(END)
    models = {}
    for name, folder in (("inbox", "javascript"), ("desk", "examples/desk-triage")):
        models[name] = json.loads((ROOT / folder / "model.json").read_bytes())
    runtime = (ROOT / "javascript/jac.mjs").read_text(encoding="utf-8")
    if "</script" in runtime.lower():
        raise ValueError("Check the runtime for inline use before embedding it.")
    data = json.dumps(models, separators=(",", ":")).replace("<", "\\u003c")
    return before + START + runtime.rstrip() + "\nconst samples = " + data + ";\n" + END + after


if __name__ == "__main__":
    result = build()
    if sys.argv[1:] == ["--check"]:
        if result != DEMO.read_text(encoding="utf-8"):
            sys.exit("The demo is out of date. Run python tools/build_demo.py")
        print("Demo matches the JavaScript runtime and both samples.")
    elif sys.argv[1:]:
        sys.exit("Usage: python tools/build_demo.py [--check]")
    else:
        DEMO.write_bytes(result.encode("utf-8"))
