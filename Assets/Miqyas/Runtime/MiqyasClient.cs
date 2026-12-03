using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace AlAmad.Miqyas
{
    /// <summary>
    /// REST facade for Miqyas: trainee verify + attempts (score). This is the SOURCE OF TRUTH
    /// for the trainee's score/percentage and is enough to complete the journey on its own.
    ///
    /// Setup: add this component to a GameObject in the first scene. It survives scene loads.
    /// Provide the org key via the Inspector OR a miqyas.json file in persistentDataPath
    /// (preferred — keeps the key out of the build/source). See README.
    /// </summary>
    [DisallowMultipleComponent]
    public class MiqyasClient : MonoBehaviour
    {
        public static MiqyasClient Instance { get; private set; }

        [Header("Connection")]
        public string baseUrl = "https://miqyas.al-amad.com.sa";
        [Tooltip("Organization key (Miqyas → Settings → استقبال الأداء اللحظي). " +
                 "Prefer miqyas.json on the device over committing it here.")]
        public string apiKey = "";
        [Tooltip("Experiment catalog slug, e.g. access-test")]
        public string experimentSlug = "access-test";
        [Tooltip("Request timeout, seconds.")]
        public int timeoutSeconds = 15;

        [Header("Behaviour")]
        [Tooltip("Send the optional 'experiment' field on verify to receive live_session " +
                 "(needs the server verify-extension; harmless before it ships).")]
        public bool requestLiveSession = true;

        /// <summary>Locked by Al-Amad (2026-10-11). Exact string, no trailing slash.</summary>
        public const string HomePage = "https://al-amad.com.sa";

        public MiqyasTrainee CurrentTrainee { get; private set; }
        /// <summary>Non-null only inside an open live session (see MiqyasLiveSession).</summary>
        public MiqyasLiveSession LiveSession { get; private set; }
        public bool InLiveSession => LiveSession != null && LiveSession.IsValid;
        /// <summary>Idempotency/correlation key of the current attempt; null when none is open.</summary>
        public string AttemptExternalId { get; private set; }

        DateTime attemptStartedUtc;
        const string PendingKey = "miqyas_pending_attempts";

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            LoadConfigFile();
        }

        void Start() => StartCoroutine(FlushPendingAttempts());

        void LoadConfigFile()
        {
            try
            {
                var path = Path.Combine(Application.persistentDataPath, "miqyas.json");
                if (!File.Exists(path)) return;
                var cfg = JsonUtility.FromJson<MiqyasConfigFile>(File.ReadAllText(path));
                if (cfg != null)
                {
                    if (!string.IsNullOrEmpty(cfg.apiKey)) apiKey = cfg.apiKey.Trim();
                    if (!string.IsNullOrEmpty(cfg.baseUrl)) baseUrl = cfg.baseUrl.Trim().TrimEnd('/');
                }
            }
            catch (Exception e) { Debug.LogWarning("[Miqyas] miqyas.json: " + e.Message); }
        }

        public void SignOut()
        {
            CurrentTrainee = null;
            LiveSession = null;
            AttemptExternalId = null;
        }

        // ------------------------------------------------------------------ verify
        /// <summary>Verify a 6-digit trainee code. On success, populates CurrentTrainee and
        /// (when the server extension is live and the trainee has joined a session) LiveSession.</summary>
        public void VerifyTrainee(string code, Action<MiqyasTraineeLookup> onOk, Action<string> onErr)
        {
            code = (code ?? "").Trim();
            if (code.Length != 6 || !AllDigits(code)) { onErr?.Invoke("رقم المتدرّب ستة أرقام."); return; }

            var sb = new StringBuilder("{\"trainee_code\":\"").Append(code).Append("\"");
            if (requestLiveSession && !string.IsNullOrEmpty(experimentSlug))
                sb.Append(",\"experiment\":\"").Append(MiqyasJson.Esc(experimentSlug)).Append("\"");
            sb.Append("}");

            StartCoroutine(Post("/api/integrations/experiments/trainee", sb.ToString(), (http, text) =>
            {
                MiqyasTraineeLookup res = null;
                try { res = JsonUtility.FromJson<MiqyasTraineeLookup>(text); } catch { }

                if (http == 200 && res != null && res.found)
                {
                    CurrentTrainee = res.trainee;
                    LiveSession = (res.live_session != null && res.live_session.IsValid) ? res.live_session : null;
                    onOk?.Invoke(res);
                }
                // 403 = trainee's org is not (no longer) granted this experiment (un-granted / subscription cut).
                else if (http == 403) onErr?.Invoke(res != null && !string.IsNullOrEmpty(res.message)
                    ? res.message : "جهة المتدرّب غير مشتركة في هذه التجربة.");
                else if (http == 404) onErr?.Invoke("الرقم غير مسجّل.");
                else if (http == 401) onErr?.Invoke("مفتاح غير صالح. راجع فريق الأمد.");
                else onErr?.Invoke(res != null && !string.IsNullOrEmpty(res.message) ? res.message : "تعذر الاتصال بمقياس.");
            }));
        }

        // ------------------------------------------------------------------ attempts
        /// <summary>Starts a fresh attempt. Generates a stable external_id reused for finish/retries.</summary>
        public void StartAttempt(Action onOk = null, Action<string> onErr = null)
        {
            if (CurrentTrainee == null) { onErr?.Invoke("تحقق من رقم المتدرّب أولاً."); return; }
            AttemptExternalId = Guid.NewGuid().ToString();
            attemptStartedUtc = DateTime.UtcNow;
            StartCoroutine(Post("/api/integrations/experiments/attempts",
                AttemptBody("started", null, null, null), (http, text) =>
            {
                if (http == 200) onOk?.Invoke();
                else onErr?.Invoke("تعذر تسجيل بدء المحاولة (" + http + ").");
            }));
        }

        /// <summary>
        /// Finishes the current attempt with a score. metricsJson is an optional raw JSON object,
        /// e.g. {"mistakes":2,"duration_seconds":540}.
        /// NOTE: the API silently DROPS a bad score (the attempt is then saved with no score), so
        /// this method validates on the headset: max_score must be > 0, and score is clamped to
        /// [0, max_score]. Numbers are always sent as JSON numbers.
        /// </summary>
        public void FinishAttempt(float score, float maxScore, bool completed = true,
                                  string metricsJson = null, Action onOk = null, Action<string> onErr = null)
        {
            if (CurrentTrainee == null || string.IsNullOrEmpty(AttemptExternalId))
            { onErr?.Invoke("لا توجد محاولة جارية."); return; }
            if (maxScore <= 0) { onErr?.Invoke("max_score must be greater than zero."); return; }
            if (score < 0) score = 0;
            if (score > maxScore) score = maxScore;

            string body = AttemptBody(completed ? "completed" : "aborted", score, maxScore, metricsJson);
            StartCoroutine(Post("/api/integrations/experiments/attempts", body, (http, text) =>
            {
                if (http == 200) { AttemptExternalId = null; onOk?.Invoke(); }
                else
                {
                    if (http == 0 || http >= 500) EnqueueAttempt(body); // store-and-forward
                    onErr?.Invoke(http == 0
                        ? "لا يوجد اتصال؛ حُفظت النتيجة وستُرسل لاحقاً."
                        : "تعذر حفظ النتيجة (" + http + ").");
                }
            }));
        }

        string AttemptBody(string status, float? score, float? maxScore, string metricsJson)
        {
            var sb = new StringBuilder("{");
            sb.Append("\"trainee_code\":\"").Append(CurrentTrainee.code).Append("\",");
            sb.Append("\"experiment\":\"").Append(MiqyasJson.Esc(experimentSlug)).Append("\",");
            sb.Append("\"status\":\"").Append(status).Append("\",");
            sb.Append("\"external_id\":\"").Append(AttemptExternalId).Append("\",");
            sb.Append("\"started_at\":\"").Append(MiqyasJson.Iso(attemptStartedUtc)).Append("\"");
            if (status != "started") sb.Append(",\"ended_at\":\"").Append(MiqyasJson.NowIso()).Append("\"");
            if (score.HasValue) sb.Append(",\"score\":").Append(MiqyasJson.Num(score.Value));
            if (maxScore.HasValue) sb.Append(",\"max_score\":").Append(MiqyasJson.Num(maxScore.Value));
            if (!string.IsNullOrEmpty(metricsJson)) sb.Append(",\"metrics\":").Append(metricsJson);
            sb.Append(",\"client_info\":\"")
              .Append(MiqyasJson.Esc(Application.productName + " " + Application.version)).Append("\"");
            sb.Append("}");
            return sb.ToString();
        }

        // ------------------------------------------------- offline attempt queue
        [Serializable] class PendingQueue { public List<string> items = new List<string>(); }

        void EnqueueAttempt(string body)
        {
            var q = LoadQueue();
            q.items.Add(body);
            PlayerPrefs.SetString(PendingKey, JsonUtility.ToJson(q));
            PlayerPrefs.Save();
        }

        PendingQueue LoadQueue()
        {
            var raw = PlayerPrefs.GetString(PendingKey, "");
            if (string.IsNullOrEmpty(raw)) return new PendingQueue();
            try { return JsonUtility.FromJson<PendingQueue>(raw) ?? new PendingQueue(); }
            catch { return new PendingQueue(); }
        }

        IEnumerator FlushPendingAttempts()
        {
            var q = LoadQueue();
            if (q.items.Count == 0) yield break;
            var remaining = new List<string>();
            foreach (var body in q.items)
            {
                long status = -1;
                yield return Post("/api/integrations/experiments/attempts", body, (c, _) => status = c);
                if (status == 0 || status >= 500) remaining.Add(body); // keep only still-failing
            }
            q.items = remaining;
            PlayerPrefs.SetString(PendingKey, JsonUtility.ToJson(q));
            PlayerPrefs.Save();
        }

        // ------------------------------------------------------------------ http
        internal IEnumerator Post(string path, string json, Action<long, string> done)
        {
            if (string.IsNullOrEmpty(apiKey)) { Debug.LogError("[Miqyas] API key not set."); done(401, ""); yield break; }
            using (var req = new UnityWebRequest(baseUrl.TrimEnd('/') + path, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.SetRequestHeader("Accept", "application/json");
                req.SetRequestHeader("Authorization", "Bearer " + apiKey);
                req.timeout = timeoutSeconds;
                yield return req.SendWebRequest();

                long code = req.result == UnityWebRequest.Result.ConnectionError ? 0 : req.responseCode;
                if (code != 200) Debug.LogWarning("[Miqyas] " + path + " -> " + code + " " + req.downloadHandler.text);
                done(code, req.downloadHandler.text);
            }
        }

        static bool AllDigits(string s)
        {
            foreach (char c in s) if (c < '0' || c > '9') return false;
            return true;
        }
    }
}
