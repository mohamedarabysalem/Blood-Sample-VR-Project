using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using Newtonsoft.Json;
using TMPro;

public class StartExperiment : MonoBehaviour
{
    [Header("UI Reference (Optional)")]
    public TextMeshProUGUI statusText;

    private string baseUrl = "https://dashboard.al-amad.com.sa/api/vr/experiments/";

    // ---------- Response Classes ----------
    [System.Serializable]
    public class Attempt
    {
        public int id;
        public string status;
        public string started_at;
        public int cohort_id;
    }

    [System.Serializable]
    public class Experiment
    {
        public int id;
        public string title;
    }

    [System.Serializable]
    public class Session
    {
        public string session_id;
        public string launch_url;
        public string token;
        public string token_type;
        public string expires_at;
        public bool stubbed;
    }

    [System.Serializable]
    public class Vr
    {
        public string token;
        public string token_type;
        public string expires_at;
        public Session session;
        public bool stubbed;
    }

    [System.Serializable]
    public class ExperimentAttemptResponse
    {
        public Attempt attempt;
        public Experiment experiment;
        public Vr vr;
    }
    private void Start()
    {
        StartExperimentAttempt(5);
    }
    // ---------- Main Logic ----------
    public void StartExperimentAttempt(int experimentId)
    {
        string token = PlayerPrefs.GetString("auth_token", "");
        if (string.IsNullOrEmpty(token))
        {
            Debug.LogError("⚠️ No auth token found. Please login first.");
            if (statusText) statusText.text = "⚠️ Please login first.";
            return;
        }

        StartCoroutine(PostExperimentAttempt(experimentId, token));
    }

    private IEnumerator PostExperimentAttempt(int experimentId, string token)
    {
        string url = baseUrl + experimentId + "/attempts";
        Debug.Log("📡 Sending POST request to: " + url);

        UnityWebRequest request = new UnityWebRequest(url, "POST");
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");
        request.SetRequestHeader("Authorization", "Bearer " + token);
        request.timeout = 15;

        yield return request.SendWebRequest();

#if UNITY_2020_1_OR_NEWER
        bool hasError = request.result == UnityWebRequest.Result.ConnectionError || request.result == UnityWebRequest.Result.ProtocolError;
#else
        bool hasError = request.isNetworkError || request.isHttpError;
#endif

        if (hasError)
        {
            Debug.LogError($"❌ Failed: {request.responseCode} - {request.error}");
            Debug.LogError("Response: " + request.downloadHandler.text);
            if (statusText) statusText.text = "❌ Experiment start failed.";
            yield break;
        }

        string jsonResponse = request.downloadHandler.text;
        Debug.Log("✅ Raw Response: " + jsonResponse);

        try
        {
            var response = JsonConvert.DeserializeObject<ExperimentAttemptResponse>(jsonResponse);

            if (response != null && response.attempt != null)
            {
                PlayerPrefs.SetInt("attempt_id", response.attempt.id);
                if (statusText)
                    statusText.text = $"✅ Experiment '{response.experiment.title}' started!";
            }
            else
            {
                Debug.LogWarning("⚠️ Invalid response structure.");
                if (statusText) statusText.text = "⚠️ Invalid response.";
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogError("❌ Failed to parse response: " + ex.Message);
            Debug.Log("Raw JSON: " + jsonResponse);
            if (statusText) statusText.text = "⚠️ Error parsing response.";
        }
    }
}
