using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using AlAmad.Miqyas;
using UnityEngine;
using UnityEngine.Networking;

// Tour-side glue for the Miqyas platform (SDK in Assets/Miqyas, see its README).
// REST (MiqyasClient) carries the score; xAPI (MiqyasXapi) carries per-mark evidence.
// The MiqyasClient/MiqyasXapi components live on the "Miqyas" root object and survive scene reloads (RestartExp).
public class AlAmadApi : MonoBehaviour
{
    public static bool IsLoggedIn => MiqyasClient.Instance != null && MiqyasClient.Instance.CurrentTrainee != null;
    public static string UserName => IsLoggedIn ? MiqyasClient.Instance.CurrentTrainee.name : "";

    // True from the start button until the finish button (or an abort).
    public static bool AttemptOpen { get; private set; }

    // Scoring: 5 marks (UI end buttons), up to 1 point each, each counted once per attempt.
    // Marks with info pages are worth (pages read / InfoPages[mark]) — see InfoPage.
    public const int MaxMarks = 5;
    private static readonly Dictionary<string, int> InfoPages = new Dictionary<string, int>
    {
        { "p02_question3", 3 },
        { "p04_hr", 3 },
    };
    // xAPI scene per mark (Miqyas allows S0–S7; S0 = experience start).
    private static readonly Dictionary<string, string> MarkScenes = new Dictionary<string, string>
    {
        { "p02_question3", "S1" },
        { "p02_courts", "S2" },
        { "p04_hr", "S3" },
        { "p08_characters", "S4" },
        { "p08_apps", "S5" },
    };
    private const string LastScene = "S5";

    private static readonly Dictionary<string, double> marks = new Dictionary<string, double>();
    private static readonly HashSet<string> infoSeen = new HashSet<string>(); // "markId/pageName"
    public static double Score { get; private set; }

    private static float attemptStartTime;
    private static DateTime attemptStartedUtc;

    // Open attempt saved on the device, so one left open by a quit/crash is aborted on the next launch.
    private const string OpenAttemptKey = "alamad_open_attempt";

    // onDone(success, errorMessage) — errorMessage is Arabic and safe to show to the user.
    public void Login(string code, Action<bool, string> onDone)
    {
        MiqyasClient.Instance.VerifyTrainee(code,
            lookup =>
            {
                Debug.Log($"[AlAmadApi] Logged in as {lookup.trainee.name} (live session: {MiqyasClient.Instance.InLiveSession})");
                onDone(true, null);
            },
            msg => onDone(false, msg));
    }

    // For UI buttons (welcome page start button). Runs in the background; the tour does not wait.
    // The dashboard duration counts from here.
    public void StartAttemptButton()
    {
        if (!IsLoggedIn) { Debug.LogWarning("[AlAmadApi] Start attempt: not logged in"); return; }

        // An attempt still open here was never finished — close it as aborted first.
        if (AttemptOpen) SendAbort(AbortBody());

        marks.Clear();
        infoSeen.Clear();
        Score = 0;

        MiqyasClient.Instance.StartAttempt(
            () => Debug.Log($"[AlAmadApi] Attempt {MiqyasClient.Instance.AttemptExternalId} started"),
            err =>
            {
                Debug.LogWarning($"[AlAmadApi] Start attempt failed: {err}");
                AttemptOpen = false;
                ClearOpenAttempt();
            });
        // StartAttempt sets the id synchronously; remember it until finish.
        AttemptOpen = true;
        attemptStartTime = Time.realtimeSinceStartup;
        attemptStartedUtc = DateTime.UtcNow;
        SaveOpenAttempt();

        var x = MiqyasXapi.Instance;
        if (x != null)
        {
            // Contract scene S0 = pressing "start tour".
            x.ExperienceStarted("تهيئة الموظفين الجدد — ديوان المظالم");
            x.SceneStarted("S0");
            x.SceneCompleted("S0", 1, 1);
        }
    }

    // Called by InfoPage when an info page is shown.
    public static void InfoSeen(string markId, string pageName)
    {
        if (infoSeen.Add(markId + "/" + pageName))
            Debug.Log($"[AlAmadApi] Info read: {markId}/{pageName}");
    }

    // For UI end buttons: awards this mark's points (once) and sends it over xAPI.
    public void Mark(string markId)
    {
        if (!AttemptOpen || marks.ContainsKey(markId)) return;

        double points = 1;
        int pages = 0, read = 0;
        if (InfoPages.TryGetValue(markId, out pages))
        {
            foreach (var key in infoSeen) if (key.StartsWith(markId + "/")) read++;
            points = Math.Min(read, pages) / (double)pages;
        }

        marks[markId] = points;
        Score = 0;
        foreach (var p in marks.Values) Score += p;
        Score = Math.Round(Score, 2);
        Debug.Log($"[AlAmadApi] Mark '{markId}' +{points:0.##} → score {Score}/{MaxMarks}");

        var x = MiqyasXapi.Instance;
        if (x == null || !MarkScenes.TryGetValue(markId, out string scene)) return;
        x.SceneStarted(scene, markId);
        x.ItemAttempted(scene, "station-01", points.ToString("0.##", CultureInfo.InvariantCulture),
                        correct: points >= 1, itemNameAr: markId);
        // Info pages: completed = pages read, required = pages available (1/1 for marks without pages).
        x.SceneCompleted(scene, pages > 0 ? Math.Min(read, pages) : 1, pages > 0 ? pages : 1, markId);
    }

    // For the last button before the restart page: closes the attempt as completed with the score.
    public void FinishButton()
    {
        if (!AttemptOpen) { Debug.LogWarning("[AlAmadApi] No attempt to finish"); return; }

        AttemptOpen = false; // stops marks and prevents a double finish
        double duration = Time.realtimeSinceStartup - attemptStartTime;
        if (MiqyasXapi.Instance != null) MiqyasXapi.Instance.ExperienceCompleted((float)Score, MaxMarks, duration, LastScene);

        double score = Score;
        MiqyasClient.Instance.FinishAttempt((float)score, MaxMarks, completed: true, metricsJson: Metrics(),
            onOk: () => Debug.Log($"[AlAmadApi] Attempt finished, score {score}/{MaxMarks}"),
            onErr: err =>
            {
                Debug.LogWarning($"[AlAmadApi] Finish failed: {err}");
            });
        ClearOpenAttempt();
    }

    private static string Metrics()
    {
        int duration = Mathf.RoundToInt(Time.realtimeSinceStartup - attemptStartTime);
        return "{\"duration_seconds\":" + duration +
               ",\"marks_completed\":" + marks.Count +
               ",\"marks_total\":" + MaxMarks + "}";
    }

    private void Start()
    {
        // Abort an attempt a previous run left open (quit/crash). Only once per app launch.
        if (!abortChecked)
        {
            abortChecked = true;
            string body = PlayerPrefs.GetString(OpenAttemptKey, "");
            if (!string.IsNullOrEmpty(body))
            {
                Debug.Log("[AlAmadApi] Aborting attempt left open by the last run");
                SendAbort(body);
                ClearOpenAttempt();
            }
        }
    }
    private static bool abortChecked;

    // Best effort: the request may not get out before the app closes; the saved copy is retried on next launch.
    // Not done on pause — taking the headset off for a moment should not end the attempt.
    private void OnApplicationQuit()
    {
        if (!AttemptOpen) return;
        Debug.Log("[AlAmadApi] Quit: aborting the open attempt");
        SendAbort(AbortBody());
        AttemptOpen = false;
    }

    private void SaveOpenAttempt()
    {
        PlayerPrefs.SetString(OpenAttemptKey, AbortBody());
        PlayerPrefs.Save();
    }

    private static void ClearOpenAttempt()
    {
        PlayerPrefs.DeleteKey(OpenAttemptKey);
        PlayerPrefs.Save();
    }

    // Same body MiqyasClient sends for an aborted finish (same external_id → closes the same attempt).
    private static string AbortBody()
    {
        var c = MiqyasClient.Instance;
        var sb = new StringBuilder("{");
        sb.Append("\"trainee_code\":\"").Append(c.CurrentTrainee.code).Append("\",");
        sb.Append("\"experiment\":\"").Append(MiqyasJson.Esc(c.experimentSlug)).Append("\",");
        sb.Append("\"status\":\"aborted\",");
        sb.Append("\"external_id\":\"").Append(c.AttemptExternalId).Append("\",");
        sb.Append("\"started_at\":\"").Append(MiqyasJson.Iso(attemptStartedUtc)).Append("\",");
        sb.Append("\"ended_at\":\"").Append(MiqyasJson.NowIso()).Append("\",");
        sb.Append("\"client_info\":\"").Append(MiqyasJson.Esc(Application.productName + " " + Application.version)).Append("\"");
        sb.Append("}");
        return sb.ToString();
    }

    private static void SendAbort(string body)
    {
        var c = MiqyasClient.Instance;
        if (c == null || string.IsNullOrEmpty(c.apiKey)) return;
        var req = new UnityWebRequest(c.baseUrl.TrimEnd('/') + "/api/integrations/experiments/attempts", "POST");
        req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        req.SetRequestHeader("Accept", "application/json");
        req.SetRequestHeader("Authorization", "Bearer " + c.apiKey);
        req.SendWebRequest().completed += _ => req.Dispose();
    }
}
