// JAC portable classifier v1 and v2. Browser and Node.js ES module. No external dependencies.
// Results and action payloads are data. No action is executed by this runtime.
// Treat models as sensitive. Words and phrases, including names and numbers, can
// sometimes be recovered from the file. Remove private details before teaching.
// Only selected Latin, Greek and Cyrillic capitals are folded. Ł and ł remain
// distinct. Only v2 composes message text to Unicode NFC.
const utf8 = new TextEncoder();
const MAX_BYTES = 32 * 1024 * 1024;
const REVIEW = new Map([
  ["minimal", [0.34, 0.12, 0.35]],
  ["standard", [0.45, 0.20, 0.55]],
  ["careful", [0.60, 0.30, 0.75]]
]);
const FLAGS = ["weak_score", "close_scores", "limited_overlap"];
const owns = (obj, key) => Object.prototype.hasOwnProperty.call(obj, key);
const dictionary = obj => obj !== null && typeof obj === "object" &&
  (Object.getPrototypeOf(obj) === Object.prototype || Object.getPrototypeOf(obj) === null);
const validText = (s, limit) => typeof s === "string" && s.length <= limit &&
  !/[\0\uD800-\uDFFF]/u.test(s) && /\P{White_Space}/u.test(s) && utf8.encode(s).length <= limit;
const validNumber = x => Number.isFinite(x) && Math.abs(x) <= 1e100;
const scalar = x => validNumber(x) || validText(x, 1024);
const integer = (v, lo, hi) => Number.isSafeInteger(v) && v >= lo && v <= hi;
function requireValue(ok, message = "invalid model") {
  if (!ok) throw new TypeError("JAC: " + message);
}
function fields(obj, required, optional = []) {
  requireValue(dictionary(obj) && required.every(k => owns(obj, k)) &&
    Object.keys(obj).every(k => required.includes(k) || optional.includes(k)));
}
function identifier(s) {
  requireValue(typeof s === "string" && s.length > 0 && s.length <= 64 && !/[^A-Za-z0-9_-]/.test(s),
    "invalid identifier");
  return s;
}
function list(v, min, max) {
  requireValue(Array.isArray(v) && v.length >= min && v.length <= max);
  return v;
}
function validatePayload(v, depth = 0) {
  requireValue(depth <= 32, "action payload too deep");
  if (Array.isArray(v)) {
    let size = 2 + Math.max(0, v.length - 1);
    for (const item of v) size += validatePayload(item, depth + 1);
    return size;
  } else if (dictionary(v)) {
    const keys = Object.keys(v);
    let size = 2 + Math.max(0, keys.length - 1);
    for (const k of keys) {
      requireValue(!/[\uD800-\uDFFF]/u.test(k));
      size += utf8.encode(JSON.stringify(k)).length + 1 + validatePayload(v[k], depth + 1);
    }
    return size;
  } else if (typeof v === "number") {
    requireValue(Number.isFinite(v) && Math.abs(v) <= Number.MAX_SAFE_INTEGER,
      "use text for large action numbers");
    // The compact v2 representation uses exponents below 1e-5.
    return (v !== 0 && Math.abs(v) < 1e-5 ? v.toExponential() : String(v)).length;
  } else {
    requireValue(v === null || typeof v === "boolean" ||
      (typeof v === "string" && !/[\uD800-\uDFFF]/u.test(v)));
    return utf8.encode(JSON.stringify(v)).length;
  }
}

function validatePredicate(test, available, budget, depth = 0) {
  requireValue(depth <= 16 && ++budget.count <= 2048 && dictionary(test), "invalid predicate");
  const op = test.op;
  if (op === "all" || op === "any") {
    fields(test, ["op", "conditions"]);
    for (const part of list(test.conditions, 1, 64))
      validatePredicate(part, available, budget, depth + 1);
  } else if (op === "context_eq") {
    fields(test, ["op", "key", "value"]);
    identifier(test.key);
    requireValue(scalar(test.value));
  } else if (op === "outcome" || op === "value_eq") {
    fields(test, ["op", "question", op === "outcome" ? "is" : "value"]);
    const options = available.get(identifier(test.question));
    requireValue(options, "unknown or forward question reference");
    requireValue(op === "outcome" ? ["answer", "refuse", "clarify"].includes(test.is)
      : options.includes(test.value), "unknown predicate value");
  } else throw new TypeError("JAC: unsupported predicate");
}

function validate(model) {
  fields(model, ["format", "review", "flow", "models"], ["normalization"]);
  const nfc = model.format === "jac-classifier/2";
  requireValue(nfc || model.format === "jac-classifier/1", "unknown classifier format");
  requireValue(nfc ? owns(model, "normalization") && model.normalization === "NFC" : !owns(model, "normalization"),
    "invalid normalization");
  if (nfc) requireValue(typeof "".normalize === "function" && "e\u0301".normalize("NFC") === "\u00e9",
    "Unicode NFC support required");
  requireValue(REVIEW.has(model.review), "unknown review policy");
  const { flow, models } = model;
  fields(flow, ["version", "mode", "stages", "rules", "actions", "default_action"]);
  requireValue(Number.isSafeInteger(flow.version) && flow.version > 0 &&
    ["live", "shadow"].includes(flow.mode));
  const actions = new Map(), available = new Map();
  const stages = new Set(), rules = new Set(), budget = { count: 0 };
  for (const a of list(flow.actions, 1, 64)) {
    fields(a, ["name", "payload"]);
    const id = identifier(a.name);
    requireValue(!actions.has(id) && id !== "shadow_noop" && dictionary(a.payload));
    const size = validatePayload(a.payload);
    const payload = JSON.stringify(a.payload);
    requireValue((nfc ? size : utf8.encode(payload).length) <= 16384, "action payload too large");
    actions.set(id, payload);
  }
  requireValue(actions.has(flow.default_action));
  for (const stage of list(flow.stages, 1, 32)) {
    fields(stage, ["id", "questions"], ["when"]);
    requireValue(!stages.has(identifier(stage.id)), "duplicate stage");
    stages.add(stage.id);
    if (stage.when != null) validatePredicate(stage.when, available, budget);
    for (const q of list(stage.questions, 1, 256)) {
      fields(q, ["id", "kind", "options"], ["gate"]);
      const id = identifier(q.id);
      requireValue(q.kind === "choice" && available.size < 256 && !available.has(id));
      const options = list(q.options, 2, 255);
      requireValue(options.every(x => validText(x, 1024)) && new Set(options).size === options.length);
      available.set(id, options);
      const g = q.gate;
      if (g != null) {
        fields(g, ["fallback"], ["min_confidence", "on_refuse", "on_clarify", "on_no_confidence"]);
        requireValue(actions.has(g.fallback));
        const low = g.min_confidence;
        requireValue(low == null || (Number.isFinite(low) && low >= 0 && low <= 1));
        for (const attr of ["on_refuse", "on_clarify", "on_no_confidence"])
          requireValue(!owns(g, attr) || ["fallback", "continue"].includes(g[attr]));
        requireValue(low != null || g.on_no_confidence !== "continue");
      }
    }
  }
  for (const r of list(flow.rules, 0, 256)) {
    fields(r, ["id", "when", "action"]);
    requireValue(!rules.has(identifier(r.id)) && actions.has(r.action));
    rules.add(r.id);
    validatePredicate(r.when, available, budget);
  }
  requireValue(dictionary(models) && Object.keys(models).length === available.size, "model set mismatch");
  const index = new Map();
  let cells = 0;
  for (const [id, options] of available) {
    requireValue(owns(models, id), "missing question model");
    const m = models[id];
    fields(m, ["labels", "terms", "floor", "margin"], ["opposition", "stop_mask"]);
    const labels = list(m.labels, options.length, options.length + 1);
    requireValue(options.every((v, i) => labels[i] === v) &&
      (labels.length === options.length || labels[options.length] === null), "label mismatch");
    for (const x of [m.floor, m.margin]) requireValue(Number.isFinite(x) && x >= 0 && x <= 1);
    const terms = new Map();
    let last = -1;
    const rows = list(m.terms, 1, 200000);
    cells += rows.length * labels.length;
    requireValue(cells <= 4000000, "too many term weights");
    for (const row of rows) {
      list(row, labels.length + 2, labels.length + 2);
      const [code, idf, ...weights] = row;
      requireValue(integer(code, 0, 0xffffffff) && code > last &&
        Number.isSafeInteger(idf) && idf > 0 && weights.every(Number.isSafeInteger), "invalid term");
      terms.set(code, [idf / 100000, weights.map(w => w / 100000)]);
      last = code;
    }
    // Older v1 files have no teaching counts. A cue then merits review.
    const warn = [];
    if (owns(m, "opposition")) {
      for (const pair of list(m.opposition, labels.length, labels.length)) {
        const [negative, total] = list(pair, 2, 2);
        requireValue(integer(total, 1, 5100) && integer(negative, 0, total), "invalid opposition counts");
        warn.push(5 * negative <= total);
      }
    }
    const masks = owns(m, "stop_mask") ? list(m.stop_mask, labels.length, labels.length).slice()
      : Array(labels.length).fill(0);
    for (const mask of masks) requireValue(integer(mask, 0, 8388607), "invalid stop mask");
    index.set(id, { labels: labels.slice(), terms, floor: m.floor, margin: m.margin, warn, masks });
  }
  return { flow: JSON.parse(JSON.stringify(flow)), index, actions, nfc };
}


// The format specifies Unicode scalar ranges. Locale casing and UTF-16 substring
// indexes would give different hashes for some languages and supplementary characters.
function* wordsOf(text) {
  const chars = [];
  for (const ch of text) {
    let n = ch.codePointAt(0);
    if ((n >= 65 && n <= 90) || (n >= 192 && n <= 214) || (n >= 216 && n <= 222) ||
        (n >= 1040 && n <= 1071) || (n >= 913 && n <= 929) || (n >= 931 && n <= 939)) n += 32;
    if ((n >= 48 && n <= 57) || (n >= 97 && n <= 122) ||
        (n >= 192 && !((n >= 8192 && n <= 8303) || (n >= 12288 && n <= 12351) ||
          n === 65279 || n === 65292 || n === 65281 || n === 65311 || n === 65306 || n === 65307))) {
      chars.push(String.fromCodePoint(n));
    } else if (chars.length) {
      yield chars.join("");
      chars.length = 0;
    }
  }
  if (chars.length) yield chars.join("");
}

function features(text) {
  const terms = new Map();
  function add(key, weight) {
    let code = 2166136261;
    for (const b of utf8.encode(key)) code = Math.imul(code ^ b, 16777619);
    code >>>= 0;
    terms.set(code, (terms.get(code) || 0) + weight);
  }
  let previous;
  for (const word of wordsOf(text)) {
    add("w/" + word, 2);
    if (previous !== undefined) add("b/" + previous + " " + word, 1.35);
    previous = word;
    const chars = ["^", ...word, "$"];
    for (let n = 3; n <= 5; n++)
      for (let i = 0; i + n <= chars.length; i++) add("c/" + chars.slice(i, i + n).join(""), 0.65);
  }
  return [...terms].sort((a, b) => a[0] - b[0]);
}


const NEGATIVE = new Set("no not never without cannot neither nor avoid refrain".split(" "));
const ROOTS = new Set("don doesn didn won wouldn can shouldn couldn isn aren wasn weren hasn haven hadn mustn needn shan ain".split(" "));
const PREFIX = new Set("please pls kindly but and so just instead then you".split(" "));
const DIRECT = new Set(["never", "avoid", "refrain"]);
const BEFORE_NO = new Set(["", "please", "pls", "kindly"]);
const BEFORE_REPORT = new Set(["i", "we", "they", "still"]);
const CONDITIONAL = new Set(["didn", "didnt", "wouldn", "wouldnt"]);
const PAIRS = new Set([
  "hold off", "as is", "instead of", "rather than", "no need", "no longer", "not want", "not wish",
  "not asking", "never asked", "must never", "should never", "under no", "dont want", "dont wish",
  "rather not", "prefer not", "should stay", "must stay", "never want", "never wish", "never need",
  "not need", "dont need"
]);
const PRESERVE = new Set("alone unchanged intact open active enabled untouched same existing current idle stopped on live off disabled saved private".split(" "));
// Bit positions are part of the model format. Unknown legacy masks are zero.
const STOP_BITS = new Map((
  "stop quit revoke cancel forget scrap undo disable off nobody skip withhold " +
  "preserve halt cease withdraw suspend pause abort prevent block abandon discontinue"
).split(" ").map((word, i) => [word, 1 << i]));

// Read English cues once per message. Each answer uses its own teaching.
function oppositeRequest(text) {
  let before = "", previous = "", keepWindow = 0, noWindow = 0, stops = 0, weak = false;
  for (const word of wordsOf(text)) {
    const pair = previous + " " + word;
    if (((!previous || PREFIX.has(previous)) && DIRECT.has(word)) ||
        (word === "no" && BEFORE_NO.has(previous)) ||
        (word === "dont" && !BEFORE_REPORT.has(previous)) ||
        (!BEFORE_REPORT.has(before) && (pair === "do not" || pair === "don t")) ||
        PAIRS.has(pair) || (before === "don" && previous === "t" &&
          (word === "want" || word === "wish" || word === "need")) ||
        ((before === "rather" || before === "prefer") && previous === "you" && CONDITIONAL.has(word)) ||
        (keepWindow > 0 && PRESERVE.has(word)) || (noWindow > 0 && (word === "needed" || word === "required")))
      return { direct: true, weak: false, stops: 0 };
    // The older "as is" and preservation cues are covered by the direct rules.
    if (NEGATIVE.has(word) || (word.endsWith("t") && ROOTS.has(word.slice(0, -1))) ||
        (word === "t" && ROOTS.has(previous))) weak = true;
    stops |= STOP_BITS.get(word) || 0;
    keepWindow = word === "leave" || word === "keep" || word === "stay" ? 6 : Math.max(0, keepWindow - 1);
    noWindow = word === "no" ? 6 : Math.max(0, noWindow - 1);
    before = previous;
    previous = word;
  }
  return { direct: false, weak, stops };
}

function displayV2(value) {
  const scaled = value * 1e7, lo = Math.floor(scaled), part = scaled - lo;
  return (part < 0.5 || (part === 0.5 && lo % 2 === 0) ? lo : lo + 1) / 1e7;
}

function score(model, features, cutoffs, cue, nfc) {
  const { labels, terms, floor, margin, warn } = model;
  const scores = Array(labels.length).fill(0);
  let norm = 0, matches = 0;
  for (const [code, count] of features) {
    const term = terms.get(code);
    if (!term) continue;
    matches++;
    const u = count * term[0];
    norm += u * u;
    for (let j = 0; j < scores.length; j++) scores[j] += u * term[1][j];
  }
  const length = Math.sqrt(norm);
  if (length) for (let j = 0; j < scores.length; j++) scores[j] /= length;
  const [first, second] = scores.map((_, i) => i).sort((a, b) => scores[b] - scores[a] || a - b);
  const best = scores[first], gap = best - scores[second];
  const coverage = features.length ? matches / features.length : 0;
  let reason, outcome = "refuse";
  if (!norm) reason = "no_features";
  else if (labels[first] === null) reason = "trained_none";
  else if (best < floor) reason = "weak_match";
  else if (gap < margin) { reason = "too_close"; outcome = "clarify"; }
  else { reason = "selected"; outcome = "answer"; }
  const choice = outcome === "answer" ? labels[first] : null;
  const values = [best, gap, coverage];
  const reasons = choice === null ? [] : FLAGS.filter((_, i) => values[i] < cutoffs[i]);
  if (choice !== null && (cue.direct || (cue.weak && (!warn.length || warn[first])) ||
      (cue.stops & ~model.masks[first]) !== 0))
    reasons.push("opposite_request");
  const show = nfc ? displayV2 : x => Number(x.toFixed(7));
  return {
    kind: "choice", outcome, choice, value: choice, confidence: null, review: reasons.length > 0,
    receipt: { reason, score: show(best), margin: show(gap), coverage: show(coverage), reasons }
  };
}

function matches(test, answers, context) {
  const op = test.op;
  if (op === "all") return test.conditions.every(x => matches(x, answers, context));
  if (op === "any") return test.conditions.some(x => matches(x, answers, context));
  if (op === "context_eq") return owns(context, test.key) && context[test.key] === test.value;
  const answer = answers.get(test.question);
  if (!answer) return false;
  if (op === "outcome") return answer.outcome === test.is;
  return answer.outcome === "answer" && answer.choice === test.value;
}

function gateResult(stage, question, answer) {
  const g = question.gate;
  const minimum = g?.min_confidence ?? null;
  let status = "not_configured", fallback = null;
  if (g) {
    if (answer.outcome === "answer" && minimum === null) status = "not_required";
    else {
      const key = answer.outcome === "answer" ? "no_confidence" : answer.outcome;
      const bypass = g["on_" + key] === "continue";
      status = key + (bypass ? "_bypass" : "_fallback");
      if (!bypass) fallback = g.fallback;
    }
  }
  return { stage, question: question.id, status, confidence: null, min_confidence: minimum,
    fallback_action: fallback };
}

// JSON.parse keeps only the last duplicate key. Reject duplicates in validated JSON
// before they can silently change a question, coefficient or rule.
function uniqueKeys(source) {
  const stack = [];
  const tokens = /[{}]|"(?:[^"\\]|\\.)*"\s*:?/g;
  let item;
  while ((item = tokens.exec(source))) {
    const part = item[0];
    if (part === "{") stack.push(new Set());
    else if (part === "}") stack.pop();
    else if (part.endsWith(":")) {
      const obj = stack[stack.length - 1];
      const name = JSON.parse(part.slice(0, -1));
      requireValue(!obj.has(name), "duplicate JSON key");
      obj.add(name);
    }
  }
}

export class Classifier {
  #flow;
  #index;
  #actions;
  #cutoffs;
  #nfc;

  constructor(model) {
    const { flow, index, actions, nfc } = validate(model);
    const serialized = JSON.stringify(model);
    requireValue(serialized.length <= MAX_BYTES && utf8.encode(serialized).length <= MAX_BYTES, "model too large");
    this.#flow = flow;
    this.#index = index;
    this.#actions = actions;
    this.#cutoffs = REVIEW.get(model.review);
    this.#nfc = nfc;
  }

  static parse(source) {
    requireValue(typeof source === "string" && source.length <= MAX_BYTES &&
      utf8.encode(source).length <= MAX_BYTES, "invalid model size");
    let model;
    try {
      model = JSON.parse(source);
      uniqueKeys(source);
    } catch {
      throw new TypeError("JAC: malformed model JSON");
    }
    return new Classifier(model);
  }

  run(text, context = {}) {
    requireValue(validText(text, 65536), "invalid input text");
    requireValue(dictionary(context) && Object.keys(context).length <= 64, "invalid context");
    for (const [key, value] of Object.entries(context)) {
      identifier(key);
      requireValue(scalar(value), "invalid context value");
    }
    if (this.#nfc) text = text.normalize("NFC");
    const flow = this.#flow, vector = features(text), cue = oppositeRequest(text);
    const answers = [], gates = [], stages = [], byId = new Map();
    let action = null, ruleMatched = null, review = false;
    for (const stage of flow.stages) {
      if (stage.when != null && !matches(stage.when, byId, context)) {
        stages.push({ stage: stage.id, status: "skipped" });
        continue;
      }
      // Gates choose a fallback only after the entire current stage has answered.
      for (const q of stage.questions) {
        const answer = score(this.#index.get(q.id), vector, this.#cutoffs, cue, this.#nfc);
        byId.set(q.id, answer);
        answers.push({ stage: stage.id, question: q.id, answer });
        review ||= answer.review;
        const gate = gateResult(stage.id, q, answer);
        gates.push(gate);
        action ??= gate.fallback_action;
      }
      stages.push({ stage: stage.id, status: "completed" });
      if (action !== null) break;
    }
    if (action === null) {
      const rule = flow.rules.find(r => matches(r.when, byId, context));
      action = rule?.action ?? flow.default_action;
      ruleMatched = rule?.id ?? null;
    }
    const shadow = flow.mode === "shadow";
    const payload = JSON.parse(this.#actions.get(action));
    return {
      action: shadow ? "shadow_noop" : action, payload: shadow ? {} : payload, mode: flow.mode,
      flow_version: flow.version, rule_matched: ruleMatched,
      ...(shadow ? { intended_action: action, intended_payload: payload } : {}),
      stages, answers, gates, review
    };
  }
}
