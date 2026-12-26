"""Run from the extracted folder: python demo.py "Your test message"."""
# A model can reveal teaching words and phrases, including names and numbers.
# Remove private details before teaching, then review before sharing the file.
from pathlib import Path
import json
import sys

from jac import Classifier


def main():
    model = Classifier.load(Path(__file__).with_name("model.json"))
    text = " ".join(sys.argv[1:]) if len(sys.argv) > 1 else input("Message: ")
    # For rules that use context, pass facts as the optional second argument.
    result = model.run(text, {})
    print(json.dumps(result, indent=2))


if __name__ == "__main__":
    main()
