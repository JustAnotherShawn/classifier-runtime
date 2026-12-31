"""Compare the Just Another Classifier starters. Run from the root with python tests/smoke.py."""

import hashlib
import json
import math
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
LANGUAGES = ("python", "javascript", "csharp")
# Message, first outcome, choice, intended action, review.
CASES = (
    ("Please send my invoice.", "answer", "accounts", "accounting", False),
    ("Please do not send my invoice.", "answer", "accounts", "accounting", True),
    ("Can you send my receipt?", "clarify", None, "queue", False),
    ("?!", "refuse", None, "queue", False),
    ("Please ship my order today.", "answer", "orders", "person", True),
)


def require(condition, message):
    if not condition:
        raise SystemExit(message)


def agree(a, b):
    if type(a) in (int, float) and type(b) in (int, float):
        return math.isclose(a, b, abs_tol=1e-6, rel_tol=0)
    if isinstance(a, dict) and isinstance(b, dict):
        return a.keys() == b.keys() and all(agree(a[k], b[k]) for k in a)
    if isinstance(a, list) and isinstance(b, list):
        return len(a) == len(b) and all(agree(x, y) for x, y in zip(a, b))
    return type(a) is type(b) and a == b


def verify_manifest(folder):
    manifest = json.loads((folder / "manifest.json").read_bytes())
    for row in manifest["files"]:
        data = (folder / row["name"]).read_bytes()
        require(len(data) == row["bytes"] and hashlib.sha256(data).hexdigest() == row["sha256"],
                f"Manifest mismatch in {folder.name}/{row['name']}")


def main():
    node, dotnet = shutil.which("node"), shutil.which("dotnet")
    require(node and dotnet, "Install Node.js and the .NET 8 SDK to run all three starters.")
    with tempfile.TemporaryDirectory() as temp:
        root = Path(temp)
        for lang in LANGUAGES:
            # Never use a previous build or change the files being distributed.
            verify_manifest(ROOT / lang)
            shutil.copytree(ROOT / lang, root / lang, ignore=shutil.ignore_patterns("obj", "bin", "__pycache__"))
        env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1",
                   DOTNET_CLI_HOME=temp, NUGET_PACKAGES=str(root / "packages"),
                   DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true", PYTHONDONTWRITEBYTECODE="1")

        def run(lang, args, error=None):
            result = subprocess.run(args, cwd=root / lang, env=env, capture_output=True, timeout=120)
            if error is not None:
                require(result.returncode != 0 and error in result.stderr,
                        lang + " did not reject the invalid request as expected")
                return
            require(result.returncode == 0, lang + " failed during " + str(args[1]))
            return result.stdout

        cs = [dotnet, "bin/Release/net8.0/Example.dll"]
        run("csharp", [dotnet, "restore", "Example.csproj", "--source", "."])
        run("csharp", [dotnet, "build", "Example.csproj", "-c", "Release", "--no-restore",
                       "-p:UseSharedCompilation=false"])
        commands = {
            "python": ([sys.executable, "-B", "check.py"], [sys.executable, "-B", "demo.py"]),
            "javascript": ([node, "check.mjs"], [node, "demo.mjs"]),
            "csharp": (cs + ["--check"], cs),
        }
        for lang, (check, _) in commands.items():
            print(lang, run(lang, check).decode().strip())

        for i, (text, outcome, choice, intended, review) in enumerate(CASES):
            outputs = [json.loads(run(lang, demo + [text])) for lang, (_, demo) in commands.items()]
            result = outputs[0]
            require(all(agree(result, other) for other in outputs[1:]), f"Runtime mismatch in case {i + 1}")
            answer = result["answers"][0]["answer"]
            require(result["mode"] == "shadow" and result["action"] == "shadow_noop" and result["payload"] == {},
                    "The starter should return an inert Shadow result")
            require((answer["outcome"], answer["choice"], result["intended_action"], result["review"]) ==
                    (outcome, choice, intended, review), f"Unexpected decision in case {i + 1}")
            require(answer["confidence"] is None, "A score must not become confidence")
            if i == 1:
                require(answer["receipt"]["reasons"] == ["opposite_request"], "Missing opposite-request flag")
            if intended == "person":
                require(result["gates"][-1]["status"] == "no_confidence_fallback", "Missing gate fallback")
            print(f"{i + 1}. {outcome}, intended action {intended}, review {review}")

        # Vary only temporary fixtures. The starter model on disk stays v1.
        def fixture(lang, version, count, normalization=None):
            model = json.loads((ROOT / lang / "model.json").read_bytes())
            model["format"] = f"jac-classifier/{version}"
            if normalization is not None:
                model["normalization"] = normalization
            model["models"]["team"]["opposition"][0] = [0, count]
            (root / lang / "model.json").write_text(json.dumps(model), encoding="utf-8")

        for version in (1, 2):
            results = []
            for lang, (_, demo) in commands.items():
                form = "NFC" if version == 2 else None
                fixture(lang, version, 5100, form)
                composed, decomposed = [json.loads(run(lang, demo + [text])) for text in
                                        ("Please send my invoic\u00e9.", "Please send my invoice\u0301.")]
                require(agree(composed, decomposed) == (version == 2),
                        f"{lang}: incorrect accent handling for version {version}")
                results.append([composed, decomposed])
                fixture(lang, version, 5101, form)
                error = b"invalid integer" if lang == "csharp" else b"invalid opposition counts"
                run(lang, demo + ["test"], error)
                fixture(lang, version, 600, "NFC" if version == 1 else None)
                run(lang, demo + ["test"], b"invalid normalization")
            require(all(agree(results[0], item) for item in results[1:]),
                    f"Runtime mismatch in version {version}")
            print(f"Version {version} passed normalization and teaching count checks.")

        # Check the second bundled sample in all three languages.
        for lang, (check, _) in commands.items():
            for name in ("model.json", "checks.json"):
                shutil.copyfile(ROOT / "examples" / "desk-triage" / name, root / lang / name)
            print(lang, "desk triage", run(lang, check).decode().strip())

        # Invalid data must raise an error, not produce a refusal or a business action.
        for lang, (_, demo) in commands.items():
            run(lang, demo + [" "], b"JAC: invalid input text")
            model = root / lang / "model.json"
            data = json.loads(model.read_bytes())
            data["format"] = "unsupported"
            model.write_text(json.dumps(data), encoding="utf-8")
            run(lang, demo + ["test"], b"JAC: unknown classifier format")
        print("All three runtimes agree. Invalid input and unknown models were rejected.")


if __name__ == "__main__":
    main()
