Just Another Classifier | Portable Meaning Choice

Browser or Node.js
  node check.mjs
  node demo.mjs "your text"
For a browser, serve this directory locally and open demo.html. Select model.json. Use Classifier from jac.mjs. Anyone receiving the file can read it.

Use UTF-8. Keep model.json and its matching runtime together. The included checks use generated inputs and test portability only. The comparison in JAC used your own separate test messages.

The runtime works without JAC or an online service. It does not send messages to NeuraFrame Studio. You control how your software handles the input and result. You can use, modify and ship your trained model, including after your JAC subscription ends. The MIT license in LICENSE.txt covers the runtime and sample code.

Someone with the model may be able to work out words, names, numbers and phrases from your teaching examples. Remove private details before exporting. Labels, rules and action payloads are included.

An answer can be wrong. The review indicator estimates which answers deserve attention. Check the receipt for weak_score, close_scores, limited_overlap or opposite_request. All review levels check for English instructions such as “please do not send it”. A word such as “stop” or “cancel” can also trigger opposite_request if it never appeared in the chosen option’s usable examples. Other negative wording can trigger it when at most one in five of those examples had a negative cue. The warning can miss a reversal or flag a harmless phrase. It leaves the answer and action unchanged. Read the whole message before acting. Version 2 normalizes message text to Unicode NFC. Version 1 can distinguish accented letters from their decomposed forms. Capitalization can still matter. These readers accept up to 5,100 examples per answer. Earlier readers can reject counts above 600. Unflagged answers can also be wrong. Scores are not probabilities. The model does not include JAC's language packs or negation review. Confidence is null, so any minimum-confidence gate follows its missing-confidence policy.

Actions and payloads are data. Nothing executes them. In Shadow mode inspect intended_action while action remains shadow_noop. Add an appropriate human check before using the result for consequential decisions. Do not use untrusted model files.
