"""JAC portable classifier v1 and v2 · Python 3.9+ · standard library only.

Load a model once with Classifier.load(path). Call run(text, context) to get
decisions and inert action data. The runtime never executes an action.

Treat the model as sensitive. Anyone with it may be able to recover words
and phrases, including names and numbers, from teaching examples.
Only selected Latin, Greek and Cyrillic capitals are folded. For example,
Ł and ł remain distinct. Only v2 composes message text to Unicode NFC.
"""
import copy
import json
import math
import re
import unicodedata

_LIMIT = 9007199254740991
_REVIEW = {
    "minimal": (0.34, 0.12, 0.35),
    "standard": (0.45, 0.20, 0.55),
    "careful": (0.60, 0.30, 0.75),
}
_FLAGS = ("weak_score", "close_scores", "limited_overlap")
_WHITE = "\t\n\v\f\r \x85\xa0\u1680\u2028\u2029\u202f\u205f\u3000" + "".join(chr(i) for i in range(8192, 8203))


def _require(ok, detail="invalid model"):
    if not ok:
        raise ValueError("JAC: " + detail)


def _fields(obj, required, optional=""):
    keys = set(required.split())
    _require(type(obj) is dict and keys <= obj.keys() <= keys.union(optional.split()))


def _items(value, low, high):
    _require(type(value) is list and low <= len(value) <= high)
    return value


def _name(value):
    _require(type(value) is str and re.fullmatch("[A-Za-z0-9_-]{1,64}", value),
             "invalid identifier")
    return value


def _number(v):
    return type(v) in (int, float) and -1e100 <= v <= 1e100


def _integer(n, lo, hi):
    return _number(n) and lo <= n <= hi and int(n) == n


def _text(value, limit):
    if type(value) is not str or "\x00" in value or not value.strip(_WHITE) or len(value) > limit:
        return False
    try:
        return len(value.encode("utf-8")) <= limit
    except UnicodeError:
        return False


def _scalar(value):
    return _number(value) or _text(value, 1024)


def _validate_payload(value, depth=0):
    _require(depth <= 32, "action payload too deep")
    if type(value) is dict:
        for key, child in value.items():
            _require(type(key) is str)
            _validate_payload(child, depth + 1)
    elif type(value) is list:
        for child in value:
            _validate_payload(child, depth + 1)
    elif type(value) in (int, float):
        # JSON numbers outside the shared exact integer range can silently
        # change an identifier when another language reads the action.
        _require(-_LIMIT <= value <= _LIMIT, "use text for large action numbers")
    else:
        _require(value is None or type(value) in (bool, str))


def _payload_size(value):
    """Count compact v2 UTF-8 bytes. Call after payload validation."""
    if isinstance(value, (list, dict)):
        size = 2 + max(0, len(value) - 1)
        if isinstance(value, list):
            return size + sum(_payload_size(x) for x in value)
        return size + sum(_payload_size(k) + 1 + _payload_size(x) for k, x in value.items())
    if type(value) is float:
        if value.is_integer():
            return len(str(int(value)))
        # Python switches to scientific notation one order before v2.
        mantissa, _, exp = repr(value).partition("e")
        if not exp:
            return len(mantissa)
        if int(exp) == -5:
            return len(mantissa) + (5 if "." in mantissa else 6)
        return len(mantissa) + 1 + len(str(int(exp)))
    return len(json.dumps(value, ensure_ascii=False).encode("utf-8"))


def _predicate(test, available, budget, depth=0):
    budget[0] += 1
    _require(type(test) is dict and depth <= 16 and budget[0] <= 2048, "invalid predicate")
    op = test.get("op")
    if op in ("all", "any"):
        _fields(test, "op conditions")
        for child in _items(test["conditions"], 1, 64):
            _predicate(child, available, budget, depth + 1)
    elif op == "context_eq":
        _fields(test, "op key value")
        _name(test["key"])
        _require(_scalar(test["value"]))
    elif op in ("outcome", "value_eq"):
        _fields(test, "op question is" if op == "outcome" else "op question value")
        label = _name(test["question"])
        _require(label in available, "unknown or forward question reference")
        if op == "outcome":
            _require(test["is"] in ("answer", "refuse", "clarify"))
        else:
            _require(test["value"] in available[label], "unknown value")
    else:
        raise ValueError("JAC: unsupported predicate")


def _validate(document):
    _fields(document, "format review flow models", "normalization")
    _require(document["format"] in ("jac-classifier/1", "jac-classifier/2"), "unknown classifier format")
    nfc = document["format"] == "jac-classifier/2"
    _require(document.get("normalization") == "NFC" if nfc else "normalization" not in document,
             "invalid normalization")
    _require(document["review"] in tuple(_REVIEW), "unknown review policy")
    flow = document["flow"]
    _fields(flow, "version mode stages rules actions default_action")
    _require(_integer(flow["version"], 1, _LIMIT) and flow["mode"] in ("shadow", "live"))
    actions = {}
    for item in _items(flow["actions"], 1, 64):
        _fields(item, "name payload")
        name = _name(item["name"])
        _require(name != "shadow_noop" and name not in actions and type(item["payload"]) is dict)
        _validate_payload(item["payload"])
        size = (_payload_size(item["payload"]) if nfc else
                len(json.dumps(item["payload"], ensure_ascii=False, separators=(",", ":")).encode("utf-8")))
        _require(size <= 16384, "action payload too large")
        actions[name] = item["payload"]
    _require(_name(flow["default_action"]) in actions)
    available, stage_ids, rule_ids, budget = {}, set(), set(), [0]
    for stage in _items(flow["stages"], 1, 32):
        _fields(stage, "id questions", "when")
        name = _name(stage["id"])
        _require(name not in stage_ids, "duplicate stage")
        stage_ids.add(name)
        if stage.get("when") is not None:
            _predicate(stage["when"], available, budget)
        for q in _items(stage["questions"], 1, 256):
            _fields(q, "id kind options", "gate")
            key = _name(q["id"])
            _require(q["kind"] == "choice" and key not in available and len(available) < 256)
            opts = _items(q["options"], 2, 255)
            _require(all(_text(x, 1024) for x in opts) and len(set(opts)) == len(opts))
            available[key] = opts
            gate = q.get("gate")
            if gate is not None:
                _fields(gate, "fallback", "min_confidence on_no_confidence on_refuse on_clarify")
                _require(_name(gate["fallback"]) in actions)
                low = gate.get("min_confidence")
                _require(low is None or (_number(low) and 0 <= low <= 1))
                for attr in ("on_no_confidence", "on_refuse", "on_clarify"):
                    _require(gate.get(attr, "fallback") in ("fallback", "continue"))
                _require(low is not None or gate.get("on_no_confidence") != "continue")
    for rule in _items(flow["rules"], 0, 256):
        _fields(rule, "id when action")
        name = _name(rule["id"])
        _require(name not in rule_ids and _name(rule["action"]) in actions)
        rule_ids.add(name)
        _predicate(rule["when"], available, budget)
    models = document["models"]
    _require(type(models) is dict and models.keys() == available.keys(), "model set mismatch")
    index = {}
    cells = 0
    for key, model in models.items():
        _fields(model, "labels terms floor margin", "opposition stop_mask")
        labels = model["labels"]
        _require(labels == available[key] or labels == available[key] + [None], "label mismatch")
        for param in ("floor", "margin"):
            _require(_number(model[param]) and 0 <= model[param] <= 1)
        terms, last = {}, -1
        rows = _items(model["terms"], 1, 200000)
        cells += len(rows) * len(labels)
        _require(cells <= 4000000, "too many term weights")
        for row in rows:
            _items(row, len(labels) + 2, len(labels) + 2)
            code, idf, *values = row
            _require(_integer(code, 0, 0xFFFFFFFF) and code > last and _integer(idf, 1, _LIMIT)
                     and all(_integer(x, -_LIMIT, _LIMIT) for x in values), "invalid term")
            terms[code] = (idf / 100000, tuple(w / 100000 for w in values))
            last = code
        # Older v1 files have no teaching counts. A cue then merits review.
        warn = []
        if "opposition" in model:
            for pair in _items(model["opposition"], len(labels), len(labels)):
                negative, total = _items(pair, 2, 2)
                _require(_integer(total, 1, 5100) and _integer(negative, 0, total),
                         "invalid opposition counts")
                warn.append(5 * negative <= total)
        masks = _items(model.get("stop_mask", [0] * len(labels)), len(labels), len(labels))
        _require(all(_integer(mask, 0, 8388607) for mask in masks), "invalid stop mask")
        index[key] = (tuple(labels), terms, model["floor"], model["margin"],
                      tuple(warn), tuple(map(int, masks)))
    return copy.deepcopy(flow), index, nfc



# The wire format specifies these code-point ranges, not language-specific case folding.
def _tokens(text):
    word = []
    for letter in text:
        n = ord(letter)
        if (65 <= n <= 90 or 192 <= n <= 214 or 216 <= n <= 222 or
                1040 <= n <= 1071 or 913 <= n <= 929 or 931 <= n <= 939):
            n += 32
        if (48 <= n <= 57 or 97 <= n <= 122 or
                (n >= 192 and not (8192 <= n <= 8303 or 12288 <= n <= 12351 or
                                   n in (65279, 65292, 65281, 65311, 65306, 65307)))):
            word.append(chr(n))
        elif word:
            yield "".join(word)
            word.clear()
    if word:
        yield "".join(word)


def _features(text):
    terms = {}

    def add(key, amount):
        code = 2166136261
        for b in key.encode("utf-8"):
            code = ((code ^ b) * 16777619) & 0xFFFFFFFF
        terms[code] = terms.get(code, 0.0) + amount

    previous = None
    for word in _tokens(text):
        add("w/" + word, 2.0)
        if previous is not None:
            add("b/" + previous + " " + word, 1.35)
        previous = word
        padded = "^" + word + "$"
        for width in (3, 4, 5):
            for i in range(len(padded) - width + 1):
                add("c/" + padded[i:i + width], 0.65)
    return sorted(terms.items())


_NEGATIVE = frozenset("no not never without cannot neither nor avoid refrain".split())
_ROOTS = frozenset("don doesn didn won wouldn can shouldn couldn isn aren wasn weren hasn haven hadn mustn needn shan ain".split())
_PREFIX = frozenset("please pls kindly but and so just instead then you".split())
_PAIRS = frozenset({
    ("hold", "off"), ("as", "is"), ("instead", "of"), ("rather", "than"),
    ("no", "need"), ("no", "longer"), ("not", "want"), ("not", "wish"),
    ("not", "asking"), ("never", "asked"), ("must", "never"), ("should", "never"),
    ("under", "no"), ("dont", "want"), ("dont", "wish"),
    ("rather", "not"), ("prefer", "not"), ("should", "stay"), ("must", "stay"),
    ("never", "want"), ("never", "wish"), ("never", "need"), ("not", "need"), ("dont", "need"),
})
_PRESERVE = frozenset("alone unchanged intact open active enabled untouched same existing current idle stopped on live off disabled saved private".split())
# Bit positions are part of the model format. Unknown legacy masks are zero.
_STOP_BITS = {word: 1 << i for i, word in enumerate((
    "stop quit revoke cancel forget scrap undo disable off nobody skip withhold "
    "preserve halt cease withdraw suspend pause abort prevent block abandon discontinue"
).split())}


def _opposite_request(text):
    """Read English cues once per message. Each answer uses its own teaching."""
    before = previous = ""
    keep_window = no_window = stops = 0
    weak = False
    for word in _tokens(text):
        pair = (previous, word)
        if (((not previous or previous in _PREFIX) and word in ("never", "avoid", "refrain"))
                or (word == "no" and previous in ("", "please", "pls", "kindly"))
                or (word == "dont" and previous not in ("i", "we", "they", "still"))
                or (pair in (("do", "not"), ("don", "t")) and before not in ("i", "we", "they", "still"))
                or pair in _PAIRS
                or ((before, previous) == ("don", "t") and word in ("want", "wish", "need"))
                or (before in ("rather", "prefer") and previous == "you"
                    and word in ("didn", "didnt", "wouldn", "wouldnt"))
                or (keep_window > 0 and word in _PRESERVE)
                or (no_window > 0 and word in ("needed", "required"))):
            return True, False, 0
        # The older "as is" and preservation cues are covered by the direct rules.
        if (word in _NEGATIVE or (word.endswith("t") and word[:-1] in _ROOTS)
                or (word == "t" and previous in _ROOTS)):
            weak = True
        stops |= _STOP_BITS.get(word, 0)
        keep_window = 6 if word in ("keep", "leave", "stay") else max(0, keep_window - 1)
        no_window = 6 if word == "no" else max(0, no_window - 1)
        before, previous = previous, word
    return False, weak, stops


def _score(model, features, cutoffs, cue, nfc):
    labels, index, floor, minimum, warn, masks = model
    scores = [0.0] * len(labels)
    norm, matches = 0.0, 0
    for code, frequency in features:
        term = index.get(code)
        if term is None:
            continue
        matches += 1
        u = frequency * term[0]
        norm += u * u
        for i, weight in enumerate(term[1]):
            scores[i] += u * weight
    if norm:
        length = math.sqrt(norm)
        scores = [x / length for x in scores]
    first, second = sorted(range(len(scores)), key=lambda i: -scores[i])[:2]
    best = scores[first]
    gap = best - scores[second]
    coverage = matches / len(features) if features else 0.0
    if not norm:
        outcome, why = "refuse", "no_features"
    elif labels[first] is None:
        outcome, why = "refuse", "trained_none"
    elif best < floor:
        outcome, why = "refuse", "weak_match"
    elif gap < minimum:
        outcome, why = "clarify", "too_close"
    else:
        outcome, why = "answer", "selected"
    choice = labels[first] if outcome == "answer" else None
    reasons = [flag for flag, x, limit in zip(_FLAGS, (best, gap, coverage), cutoffs)
               if x < limit] if choice is not None else []
    direct, weak, stops = cue
    if choice is not None and (direct or (weak and (not warn or warn[first])) or (stops & ~masks[first])):
        reasons.append("opposite_request")
    def display(x):
        return round(x * 1e7) / 1e7 if nfc else round(x, 7)
    return {
        "kind": "choice", "outcome": outcome, "choice": choice, "value": choice,
        "confidence": None, "review": bool(reasons),
        "receipt": {"reason": why, "score": display(best), "margin": display(gap),
                    "coverage": display(coverage), "reasons": reasons},
    }


def _matches(test, answers, context):
    op = test["op"]
    if op in ("all", "any"):
        check = all if op == "all" else any
        return check(_matches(c, answers, context) for c in test["conditions"])
    if op == "context_eq":
        value, actual = test["value"], context.get(test["key"])
        if _number(value) and _number(actual):
            return float(actual) == float(value)
        return actual == value
    answer = answers.get(test["question"])
    if answer is None:
        return False
    if op == "outcome":
        return answer["outcome"] == test["is"]
    return answer["outcome"] == "answer" and answer["choice"] == test["value"]


def _gate(stage, question, answer):
    g = question.get("gate")
    minimum = g.get("min_confidence") if g else None
    fallback = None
    if not g:
        status = "not_configured"
    elif answer["outcome"] == "answer" and minimum is None:
        status = "not_required"
    else:
        # No portable score is a calibrated probability. Even a zero confidence
        # threshold uses the Flow's policy for unavailable confidence.
        key = "no_confidence" if answer["outcome"] == "answer" else answer["outcome"]
        if g.get("on_" + key, "fallback") == "fallback":
            status = key + "_fallback"
            fallback = g["fallback"]
        else:
            status = key + "_bypass"
    return {"stage": stage, "question": question["id"], "status": status,
            "confidence": None, "min_confidence": minimum, "fallback_action": fallback}


def _object(pairs):
    result = dict(pairs)
    _require(len(result) == len(pairs), "duplicate JSON key")
    return result


_MAX_BYTES = 32 * 1024 * 1024


class Classifier:
    """Validated, reusable model. All evaluation state is local to run()."""

    def __init__(self, model):
        try:
            size = len(json.dumps(model, separators=(",", ":"), ensure_ascii=False, allow_nan=False).encode())
            _require(size <= _MAX_BYTES, "model too large")
            self._flow, self._models, self._nfc = _validate(model)
            self._actions = {a["name"]: a["payload"] for a in self._flow["actions"]}
            self._cutoffs = _REVIEW[model["review"]]
        except (UnicodeError, TypeError, OverflowError, RecursionError):
            raise ValueError("JAC: invalid model") from None

    @classmethod
    def parse(cls, source):
        """Load UTF-8 JSON from a string or bytes, with duplicate-key checking."""
        _require(type(source) in (str, bytes) and len(source) <= _MAX_BYTES, "invalid model size")
        try:
            if isinstance(source, bytes):
                source = source.decode("utf-8")
            _require(len(source.encode()) <= _MAX_BYTES, "model too large")
            doc = json.loads(source, object_pairs_hook=_object)
        except (ValueError, RecursionError, OverflowError):
            raise ValueError("JAC: malformed model JSON") from None
        return cls(doc)

    @classmethod
    def load(cls, path):
        with open(path, "rb") as f:
            return cls.parse(f.read(_MAX_BYTES + 1))

    def run(self, text, context=None):
        """Evaluate one message. Context contains named text and numeric facts."""
        _require(_text(text, 65536), "invalid input text")
        if context is None:
            context = {}
        _require(type(context) is dict and len(context) <= 64, "invalid context")
        for key, value in context.items():
            _name(key)
            _require(_scalar(value), "invalid context value")

        flow = self._flow
        if self._nfc:
            text = unicodedata.normalize("NFC", text)
        features = _features(text)
        cue = _opposite_request(text)
        stages, gates, answers, by_id = [], [], [], {}
        selected, rule_id = None, None
        for stage in flow["stages"]:
            when = stage.get("when")
            if when is not None and not _matches(when, by_id, context):
                stages.append({"stage": stage["id"], "status": "skipped"})
                continue
            for q in stage["questions"]:
                key = q["id"]
                answer = _score(self._models[key], features, self._cutoffs, cue, self._nfc)
                by_id[key] = answer
                answers.append({"stage": stage["id"], "question": key, "answer": answer})
                gate = _gate(stage["id"], q, answer)
                gates.append(gate)
                if selected is None:
                    selected = gate["fallback_action"]
            stages.append({"stage": stage["id"], "status": "completed"})
            if selected is not None:
                break
        if selected is None:
            selected = flow["default_action"]
            for rule in flow["rules"]:
                if _matches(rule["when"], by_id, context):
                    selected, rule_id = rule["action"], rule["id"]
                    break
        shadow = flow["mode"] == "shadow"
        payload = copy.deepcopy(self._actions[selected])
        result = {
            "action": "shadow_noop" if shadow else selected,
            "payload": {} if shadow else payload, "mode": flow["mode"],
            "flow_version": int(flow["version"]), "rule_matched": rule_id,
            "stages": stages, "answers": answers, "gates": gates,
            "review": any(a["review"] for a in by_id.values()),
        }
        if shadow:
            result.update(intended_action=selected, intended_payload=payload)
        return result
