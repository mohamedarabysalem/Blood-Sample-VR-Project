# Miqyas Unity SDK (AmadXR)

Drop-in client for connecting a Unity VR experience to the **Miqyas** platform
(منظومة مقياس). Two layers:

- **`MiqyasClient`** — REST: verify the trainee, start/finish an attempt with a score.
  **This is the source of truth for the score** and completes the trainee's journey on its own.
- **`MiqyasXapi`** — xAPI (real-time performance): fine-grained evidence (scenes, items,
  decisions, hints, timing). Counts only inside a live session; otherwise sent as test events.

Built to **Contract 1.0**, verified end-to-end against the live server (2026-10-13), including a
real counted live session.

---

## Install
Import the `.unitypackage` (Assets → Import Package → Custom Package), or copy the
`Assets/Miqyas` folder into your project. Unity 2021.3+. The code is in its own assembly
(`AlAmad.Miqyas`), auto-referenced, so your existing scripts can use it with no setup.

## Setup
1. Add an empty GameObject (e.g. `Miqyas`) to your first scene.
2. Add **`MiqyasClient`** and **`MiqyasXapi`** components to it.
3. Configure the key **one** of two ways:
   - **Inspector:** set `apiKey` on `MiqyasClient` (fine for testing).
   - **Device file (preferred):** put `miqyas.json` in `Application.persistentDataPath`:
     ```json
     { "apiKey": "miq_exp_...", "baseUrl": "https://miqyas.al-amad.com.sa" }
     ```
     It overrides the Inspector.
4. Set `experimentSlug` (e.g. `access-test`).
5. **Test mode (dev, when no live session is open):** on `MiqyasXapi`, keep
   `allowTestEventsWhenNoSession` on and set `testProgramId` / `testEnrollmentId` to the test
   enrollment UUIDs Al-Amad gives you. These make xAPI statements go through as `test-event`
   (stored, but never counted). **Turn this off for production builds.**

## Keys, distribution & revocation
Use an **experience key** (`miq_exp_…`), issued from the experiment's «ربط Unity» panel. One such
key serves **every organization the experiment is granted to** — the server resolves the trainee's
org from their (globally unique) ID. So:
- **Distribution is trivial:** bake the one `miq_exp_` key into the build (Inspector or
  `miqyas.json`). The same APK then works for every granted org's headsets — no per-device
  provisioning, no MDM. (An org-level `miq_xapi_…` key also works, for a build dedicated to one org.)
- **Revocation is server-side and immediate:** when Al-Amad un-grants the experiment from an org,
  that org's trainees are rejected on the next call (`VerifyTrainee` → error "جهة المتدرّب غير
  مشتركة في هذه التجربة") — even though the APK is still installed. Nothing to push to the headset.
- **Key rotation:** an experiment can hold several active keys at once; rotate with overlap, and
  `miqyas.json` can re-key a single device without a rebuild.
- Keep the key out of source control — provide it via `miqyas.json`, not a committed Inspector value.

## Use
```csharp
MiqyasClient.Instance.VerifyTrainee("100001", lookup => {
    MiqyasClient.Instance.StartAttempt();

    var x = MiqyasXapi.Instance;
    x.ExperienceStarted();
    x.SceneStarted("S1");
    x.ItemAttempted("S1", "question-01", "answer-a", correct: true, responseMs: 3200);
    x.SceneCompleted("S1", completedCount: 2, requiredCount: 3);
    x.ExperienceCompleted(score: 8, maxScore: 10, durationSeconds: 540);

    MiqyasClient.Instance.FinishAttempt(8, 10, completed: true,
        metricsJson: "{\"mistakes\":1,\"duration_seconds\":540}");
}, err => Debug.LogError(err));
```
See `Samples/MiqyasExample.cs` for a fuller flow.

## Operational model (who does what)
- **The headset never opens a session.** Sessions are opened from the Miqyas dashboard
  («الجلسات الحية») by a trainer/owner, per cohort, with station **`ALL`** for a full run.
- Each trainee **scans the QR on their phone and joins** (also where they take the web pre/post
  tests). Joining records attendance and binds their `enrollment_id` to that session.
- Only then does the headset come in: the trainee enters their 6-digit code, `VerifyTrainee`
  returns a `live_session`, and xAPI statements count. If no session is open / not joined,
  `live_session` is null — the run still scores over REST; xAPI just won't count.

**Join ordering (important):** `VerifyTrainee` returns `live_session` only if the trainee has
**already joined**. The natural order (phone pre-test/join → headset) satisfies this. Handle a
null `live_session` gracefully: `MiqyasClient.InLiveSession` is false, so prompt the trainee to
scan the QR, then call `VerifyTrainee` again. No session-opening logic lives in the app.

Live-session response shape (verified live 2026-10-12):
`{ title, station, program_id, registration, enrollment_id }` — note the field is `station`.

## How the two layers relate
| | REST (`MiqyasClient`) | xAPI (`MiqyasXapi`) |
|---|---|---|
| Carries the score | ✅ source of truth | no (evidence only) |
| Needs a live session | no | **yes to count** (else test-event, doesn't count) |
| Idempotency key | `external_id` (auto, per attempt) | statement `id` (auto, per event) |
| Drives | %, Experiments tab, impact report | «الأداء اللحظي» real-time metrics |

Neither decides pass/fail or the certificate — those come from the **web post-test** (≥80% or
the program's threshold). Pre/post tests are taken on the trainee's phone, not in VR.

## Scoring rules (enforced client-side on purpose)
The server silently drops a bad score (the attempt then saves with no score). `FinishAttempt`
therefore requires `maxScore > 0`, clamps `score` to `[0, maxScore]`, and always sends numbers
as JSON numbers. `access-test` has no catalog maximum, so **always pass `maxScore`**.

## xAPI authoring rules (keep metrics correct)
- Only the **6 verbs** exposed here exist; anything else is rejected.
- `object.id` IRIs are built for you as
  `…/xapi/activities/<slug>/v1/scenes/<Sx>/items/<item-id>`. Use stable, lowercase item ids
  prefixed by type (`question-01`, `decision-01`, `location-01`, `step-01`, `station-01`).
- Put `is-correct`/`success` **only on scored items** (`ItemAttempted` / `StepAttempted`) — not
  on scene/experience completions. Put response time **only on items**.
- Send **exactly one** `ExperienceCompleted` per run and **one** `HintUsed` per hint shown.
- You define the scene map (S0–S7 → events → completion) for your experiment and send it to
  Al-Amad to append to the contract. The server enforces only `scene ∈ S0..S7`.

## Live sessions
When the trainee has joined the trainer's open QR session, `VerifyTrainee` returns a
`live_session`, `MiqyasClient.InLiveSession` becomes true, and xAPI statements carry the real
IDs and **count**. (Verified live 2026-10-13.) Rules that matter:
- Open the session with station **`ALL`** for a full run.
- A **rejected** statement id is final — never resent (the SDK drops it from the queue).
- Real statements must arrive **while the session is open**; flush at the end of the run before
  the trainer closes it (`MiqyasXapi.PendingCount == 0` means everything is acknowledged).

## Limits (handled by `MiqyasXapi`)
Batches of ≤100 (default 50), ≤1 MB/request. The xAPI rate limit is **120 requests + 5000
statements per minute, per *organization*** (not per key) — shared by all that org's headsets and
sources. So the ceiling is **concurrent headsets per org**: ~20 at a 10 s flush, ~60 at 30 s. The
SDK defaults to a **20 s** flush (plus a flush after each scene/experience completion), backs off
on 5xx/network, and waits out `429`.
**`/attempts` and `/trainee` have no rate limit**, so the **score always gets through** even if
xAPI is throttled — treat `429` on xAPI as drop-and-continue (the SDK does). If a single org will
run more than ~60 headsets at once, ask Al-Amad to raise the per-org ceiling (a server constant;
no client change).

## Error handling (what `VerifyTrainee` reports)
- `403` → the trainee's org isn't (no longer) granted this experiment → "جهة المتدرّب غير مشتركة
  في هذه التجربة". Show a "no access / subscription ended" screen.
- `404` → unknown code. `401` → bad/invalid key. All messages passed to `onErr` are Arabic and
  safe to display.

## Status / notes
- **Not yet compile-tested inside Unity** — authored against the shipped `MiqyasClient.cs`
  patterns and the live contract (verified via live API calls). Review in-editor on import.
- Everything in this SDK works against the live server today (REST scoring and live-counting xAPI).
