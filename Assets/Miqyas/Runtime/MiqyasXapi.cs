using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace AlAmad.Miqyas
{
    /// <summary>
    /// xAPI (real-time performance) client. Builds Contract-1.0 statements, queues them, and
    /// flushes in batches with retry/back-off. This is EVIDENCE only — the score still travels
    /// over REST (MiqyasClient). Attach to the same GameObject as MiqyasClient, or any persistent
    /// object; it reads connection + session state from MiqyasClient.Instance.
    ///
    /// Live vs test:
    ///  - In a live session (MiqyasClient.InLiveSession) statements carry the real session IDs
    ///    and COUNT on the trainee's journey.
    ///  - Otherwise, if 'allowTestEventsWhenNoSession' is on and the test IDs are set, statements
    ///    are sent with test-event:true: stored and matched but they never count. This is how you
    ///    develop before the live-session verify-extension ships.
    /// </summary>
    [DisallowMultipleComponent]
    public class MiqyasXapi : MonoBehaviour
    {
        public static MiqyasXapi Instance { get; private set; }

        [Header("Batching / retry")]
        [Tooltip("Seconds between automatic flushes. The xAPI rate limit is per ORGANIZATION " +
                 "(120 req/min), shared by all that org's headsets — 15-30s keeps headroom for " +
                 "~40-60 concurrent headsets per org. Flushes also fire on scene/experience completion.")]
        public float flushIntervalSeconds = 20f;
        [Tooltip("Max statements per request (server hard limit is 100).")]
        public int maxBatch = 50;
        [Tooltip("Initial back-off after a network/5xx failure, seconds.")]
        public float baseBackoffSeconds = 2f;
        [Tooltip("Max back-off, seconds.")]
        public float maxBackoffSeconds = 60f;

        [Header("Test mode (no live session)")]
        [Tooltip("When not in a live session, send statements with test-event:true so development works.")]
        public bool allowTestEventsWhenNoSession = true;
        [Tooltip("Test program-id (UUID) for test events. From Al-Amad for the test enrollment.")]
        public string testProgramId = "";
        [Tooltip("Test enrollment-id (UUID) for test events. From Al-Amad for the test enrollment.")]
        public string testEnrollmentId = "";

        const string EXT = "https://miqyas.al-amad.com.sa/xapi/extensions/";
        const string VERB = "https://miqyas.al-amad.com.sa/xapi/verbs/";
        const string ACT = "https://miqyas.al-amad.com.sa/xapi/activities/";
        const string XapiPath = "/api/integrations/xapi/statements";

        class Pending { public string id; public string json; }
        readonly List<Pending> queue = new List<Pending>();
        bool flushing;
        float backoff;
        string runRegistration; // test-mode registration, stable across one run

        MiqyasClient C => MiqyasClient.Instance;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            backoff = baseBackoffSeconds;
        }

        void Start() => StartCoroutine(FlushLoop());

        // ============================================================ public API

        /// <summary>Call once at the start of a run. Resets the test-mode registration.</summary>
        public void ExperienceStarted(string experienceNameAr = null)
        {
            runRegistration = MiqyasJson.NewUuid();
            Enqueue(VERB + "experience-started", "بدأ التجربة", ExpObj(), experienceNameAr,
                    "S0", null, "{\"completion\":false}");
        }

        public void SceneStarted(string scene, string sceneNameAr = null)
            => Enqueue(VERB + "scene-started", "بدأ المشهد", SceneObj(scene), sceneNameAr,
                       scene, null, "{\"completion\":false}");

        /// <summary>A scored question/decision attempt. One statement per attempt; a retry is a new
        /// call with attemptNumber + 1. Pass responseMs &lt; 0 to omit it.</summary>
        public void ItemAttempted(string scene, string itemId, string response, bool correct,
                                  int responseMs = -1, int attemptNumber = 1, string itemNameAr = null)
        {
            var r = new StringBuilder("{");
            if (response != null) r.Append("\"response\":\"").Append(MiqyasJson.Esc(response)).Append("\",");
            r.Append("\"success\":").Append(MiqyasJson.Bool(correct));
            r.Append(",\"extensions\":{");
            r.Append("\"").Append(EXT).Append("is-correct\":").Append(MiqyasJson.Bool(correct));
            if (responseMs >= 0) r.Append(",\"").Append(EXT).Append("response-time-ms\":").Append(responseMs);
            r.Append(",\"").Append(EXT).Append("attempt-number\":").Append(attemptNumber);
            r.Append("}}");
            Enqueue(VERB + "item-attempted", "نفّذ بندًا", ItemObj(scene, itemId), itemNameAr,
                    scene, itemId, r.ToString());
        }

        /// <summary>A location/point visited. Completion only, no success (not scored).</summary>
        public void LocationVisited(string scene, string itemId, string itemNameAr = null)
            => Enqueue(VERB + "item-attempted", "نفّذ بندًا", ItemObj(scene, itemId), itemNameAr,
                       scene, itemId, "{\"completion\":true}");

        /// <summary>A step/station result with sequence + hint info.</summary>
        public void StepAttempted(string scene, string itemId, bool success, bool inSequence,
                                  int hintsUsed = 0, int attemptNumber = 1, string itemNameAr = null)
        {
            var r = new StringBuilder("{\"success\":").Append(MiqyasJson.Bool(success));
            r.Append(",\"extensions\":{");
            r.Append("\"").Append(EXT).Append("is-in-sequence\":").Append(MiqyasJson.Bool(inSequence));
            r.Append(",\"").Append(EXT).Append("hints-used\":").Append(hintsUsed);
            r.Append(",\"").Append(EXT).Append("attempt-number\":").Append(attemptNumber);
            r.Append("}}");
            Enqueue(VERB + "item-attempted", "نفّذ بندًا", ItemObj(scene, itemId), itemNameAr,
                    scene, itemId, r.ToString());
        }

        /// <summary>One statement per hint actually shown, pointing at the item it helps with.</summary>
        public void HintUsed(string scene, string itemId, string itemNameAr = null)
            => Enqueue(VERB + "hint-used", "استخدم تلميحًا", ItemObj(scene, itemId), itemNameAr,
                       scene, itemId, "{}");

        public void SceneCompleted(string scene, int completedCount, int requiredCount, string sceneNameAr = null)
        {
            var r = new StringBuilder("{\"completion\":true,\"extensions\":{");
            r.Append("\"").Append(EXT).Append("completed-count\":").Append(completedCount);
            r.Append(",\"").Append(EXT).Append("required-count\":").Append(requiredCount);
            r.Append("}}");
            Enqueue(VERB + "scene-completed", "أكمل المشهد", SceneObj(scene), sceneNameAr,
                    scene, null, r.ToString());
            Flush(); // get scene evidence out promptly
        }

        /// <summary>Call once at the end of a run. Forces an immediate flush.</summary>
        public void ExperienceCompleted(float score, float maxScore, double durationSeconds,
                                        string lastScene = "S7", string experienceNameAr = null)
        {
            double scaled = maxScore > 0 ? score / maxScore : 0;
            var r = new StringBuilder("{\"completion\":true,\"score\":{");
            r.Append("\"raw\":").Append(MiqyasJson.Num(score));
            r.Append(",\"max\":").Append(MiqyasJson.Num(maxScore));
            r.Append(",\"scaled\":").Append(MiqyasJson.Num(Math.Round(scaled, 4)));
            r.Append("},\"duration\":\"").Append(MiqyasJson.Duration(durationSeconds)).Append("\"}");
            Enqueue(VERB + "experience-completed", "أكمل التجربة", ExpObj(), experienceNameAr,
                    lastScene, null, r.ToString());
            Flush();
        }

        /// <summary>Force an immediate flush (also runs automatically on the timer).</summary>
        public void Flush() { if (!flushing && queue.Count > 0) StartCoroutine(FlushNow()); }

        public int PendingCount => queue.Count;

        // ============================================================ IRIs
        string Slug => C != null && !string.IsNullOrEmpty(C.experimentSlug) ? C.experimentSlug : "experience";
        string ExpObj() => ACT + Slug;
        string SceneObj(string scene) => ACT + Slug + "/v1/scenes/" + scene;
        string ItemObj(string scene, string item) => ACT + Slug + "/v1/scenes/" + scene + "/items/" + item;

        // ============================================================ build + enqueue
        void Enqueue(string verbIri, string verbAr, string objectIri, string objectNameAr,
                     string scene, string itemId, string resultJson)
        {
            if (C == null || C.CurrentTrainee == null)
            { Debug.LogWarning("[MiqyasXapi] No verified trainee; statement dropped."); return; }

            string reg, prog, enr; bool test;
            if (C.InLiveSession)
            {
                var ls = C.LiveSession;
                reg = ls.registration; prog = ls.program_id; enr = ls.enrollment_id; test = false;
                if (!ls.AcceptsScene(scene))
                    Debug.LogWarning($"[MiqyasXapi] Scene {scene} not in station '{ls.station}'; server will reject it.");
            }
            else if (allowTestEventsWhenNoSession &&
                     !string.IsNullOrEmpty(testProgramId) && !string.IsNullOrEmpty(testEnrollmentId))
            {
                if (string.IsNullOrEmpty(runRegistration)) runRegistration = MiqyasJson.NewUuid();
                reg = runRegistration; prog = testProgramId; enr = testEnrollmentId; test = true;
            }
            else
            {
                Debug.LogWarning("[MiqyasXapi] No live session and test mode not configured; statement dropped.");
                return;
            }

            string id = MiqyasJson.NewUuid();
            string json = Build(id, verbIri, verbAr, objectIri, objectNameAr, scene, itemId, resultJson, reg, prog, enr, test);
            queue.Add(new Pending { id = id, json = json });
        }

        string Build(string id, string verbIri, string verbAr, string objectIri, string objectNameAr,
                     string scene, string itemId, string resultJson, string reg, string prog, string enr, bool test)
        {
            var sb = new StringBuilder(384);
            sb.Append("{\"id\":\"").Append(id).Append("\",");
            sb.Append("\"actor\":{\"account\":{\"homePage\":\"").Append(MiqyasClient.HomePage)
              .Append("\",\"name\":\"").Append(C.CurrentTrainee.code).Append("\"}},");
            sb.Append("\"verb\":{\"id\":\"").Append(verbIri).Append("\"");
            if (!string.IsNullOrEmpty(verbAr)) sb.Append(",\"display\":{\"ar-SA\":\"").Append(MiqyasJson.Esc(verbAr)).Append("\"}");
            sb.Append("},");
            sb.Append("\"object\":{\"id\":\"").Append(objectIri).Append("\"");
            if (!string.IsNullOrEmpty(objectNameAr))
                sb.Append(",\"definition\":{\"name\":{\"ar-SA\":\"").Append(MiqyasJson.Esc(objectNameAr)).Append("\"}}");
            sb.Append("},");
            sb.Append("\"result\":").Append(string.IsNullOrEmpty(resultJson) ? "{}" : resultJson).Append(",");
            sb.Append("\"context\":{\"registration\":\"").Append(reg).Append("\",\"extensions\":{");
            sb.Append("\"").Append(EXT).Append("contract-version\":\"1.0\",");
            sb.Append("\"").Append(EXT).Append("program-id\":\"").Append(prog).Append("\",");
            sb.Append("\"").Append(EXT).Append("enrollment-id\":\"").Append(enr).Append("\",");
            sb.Append("\"").Append(EXT).Append("scene-id\":\"").Append(scene).Append("\"");
            if (!string.IsNullOrEmpty(itemId))
                sb.Append(",\"").Append(EXT).Append("item-id\":\"").Append(MiqyasJson.Esc(itemId)).Append("\"");
            if (test) sb.Append(",\"").Append(EXT).Append("test-event\":true");
            sb.Append("}},");
            sb.Append("\"timestamp\":\"").Append(MiqyasJson.NowIso()).Append("\"}");
            return sb.ToString();
        }

        // ============================================================ flushing
        IEnumerator FlushLoop()
        {
            var wait = new WaitForSeconds(flushIntervalSeconds);
            while (true)
            {
                yield return wait;
                if (!flushing && queue.Count > 0) yield return FlushNow();
            }
        }

        IEnumerator FlushNow()
        {
            flushing = true;
            while (queue.Count > 0)
            {
                int n = Math.Min(maxBatch, queue.Count);
                var batch = queue.GetRange(0, n);
                var arr = new StringBuilder("[");
                for (int i = 0; i < batch.Count; i++) { if (i > 0) arr.Append(','); arr.Append(batch[i].json); }
                arr.Append("]");

                long status = -1; string text = null;
                yield return PostXapi(arr.ToString(), (c, t) => { status = c; text = t; });

                if (status == 200 || status == 207)
                {
                    var handled = new HashSet<string>();
                    MiqyasXapiResponse resp = null;
                    try { resp = JsonUtility.FromJson<MiqyasXapiResponse>(text); } catch { }
                    if (resp != null && resp.results != null)
                    {
                        foreach (var r in resp.results)
                        {
                            handled.Add(r.statementId); // every per-item status is FINAL -> remove
                            if (r.status == "unmatched" || r.status == "rejected")
                                Debug.LogWarning($"[MiqyasXapi] {r.status}: {r.statementId} {r.reason}");
                        }
                    }
                    // Match by statementId, never by position (mixed 207 reorders rejections).
                    queue.RemoveAll(p => handled.Contains(p.id));
                    backoff = baseBackoffSeconds;
                    // Safety: if nothing was acknowledged, avoid a hot loop.
                    if (handled.Count == 0) { yield return new WaitForSeconds(backoff); }
                }
                else if (status == 429)
                {
                    // Rate limited: nothing stored, safe to resend. Wait to the next minute + jitter.
                    float wait = SecondsToNextMinute() + UnityEngine.Random.Range(0.5f, 3f);
                    yield return new WaitForSeconds(wait);
                }
                else if (status == 400 || status == 401 || status == 413)
                {
                    // Request-level error we can't fix by retrying blindly; log and drop this batch
                    // to avoid a poison-pill loop. (400/413 = malformed/oversized; 401 = bad key.)
                    Debug.LogError($"[MiqyasXapi] Request rejected ({status}); dropping {batch.Count} statement(s). {text}");
                    var ids = new HashSet<string>(); foreach (var p in batch) ids.Add(p.id);
                    queue.RemoveAll(p => ids.Contains(p.id));
                }
                else // 0 network / 5xx: keep batch, exponential back-off
                {
                    yield return new WaitForSeconds(backoff);
                    backoff = Mathf.Min(maxBackoffSeconds, backoff * 2f);
                }
            }
            flushing = false;
        }

        IEnumerator PostXapi(string body, Action<long, string> done)
        {
            if (C == null || string.IsNullOrEmpty(C.apiKey)) { Debug.LogError("[MiqyasXapi] API key not set."); done(401, ""); yield break; }
            using (var req = new UnityWebRequest(C.baseUrl.TrimEnd('/') + XapiPath, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.SetRequestHeader("Accept", "application/json");
                req.SetRequestHeader("X-Experience-API-Version", "1.0.3");
                req.SetRequestHeader("Authorization", "Bearer " + C.apiKey);
                req.timeout = C.timeoutSeconds;
                yield return req.SendWebRequest();
                long code = req.result == UnityWebRequest.Result.ConnectionError ? 0 : req.responseCode;
                done(code, req.downloadHandler.text);
            }
        }

        static float SecondsToNextMinute()
        {
            var now = DateTime.UtcNow;
            return (float)(60 - now.Second - now.Millisecond / 1000.0);
        }
    }
}
