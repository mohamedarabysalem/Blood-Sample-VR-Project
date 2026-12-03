using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using TMPro;
using Newtonsoft.Json;

public class FinishExperiment : MonoBehaviour
{
    [Header("UI Reference (Optional)")]
    public TextMeshProUGUI statusText;

    private string baseUrl = "https://dashboard.al-amad.com.sa/api/vr/attempts/";

    [System.Serializable]
    public class FinishRequest
    {
        public string status;
        public float score;

        public FinishRequest(string status, float score)
        {
            this.status = status;
            this.score = score;
        }
    }

    [System.Serializable]
    public class FinishResponse
    {
        public string message;
        public string status;
        public float score;
    }

    /// <summary>
    /// Call this to finish an attempt.
    /// </summary>
    /// 
    private void Start()
    {
        FinishCurrentExperiment(10);
    }
    public void FinishCurrentExperiment(float score)
    {
        int attemptId = PlayerPrefs.GetInt("attempt_id", -1);
        string token = PlayerPrefs.GetString("auth_token", "");

        if (attemptId == -1)
        {
            Debug.LogError("⚠️ No attempt ID found. Start an experiment first.");
            if (statusText) statusText.text = "⚠️ No attempt ID found.";
            return;
        }

        if (string.IsNullOrEmpty(token))
        {
            Debug.LogError("⚠️ No token found. Please login first.");
            if (statusText) statusText.text = "⚠️ Please login first.";
            return;
        }

        StartCoroutine(FinishAttempt(attemptId, token, score));
    }

    private IEnumerator FinishAttempt(int attemptId, string token, float score)
    {
        string url = $"{baseUrl}{attemptId}/finish";
        Debug.Log($"📡 Sending finish request to: {url}");

        var finishBody = new FinishRequest("completed", score);
        string jsonBody = JsonConvert.SerializeObject(finishBody);
        byte[] bodyRaw = System.Text.Encoding.UTF8.GetBytes(jsonBody);

        UnityWebRequest request = new UnityWebRequest(url, "POST");
        request.uploadHandler = new UploadHandlerRaw(bodyRaw);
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
            Debug.LogError($"❌ Finish failed: {request.responseCode} - {request.error}");
            Debug.LogError("Response: " + request.downloadHandler.text);
            if (statusText) statusText.text = "❌ Failed to finish experiment.";
            yield break;
        }

        string responseText = request.downloadHandler.text;
        Debug.Log("✅ Finish Response: " + responseText);

        try
        {
            var response = JsonConvert.DeserializeObject<FinishResponse>(responseText);
            if (statusText)
                statusText.text = $"✅ Experiment finished (Score: {ScoreDataHolder.score})";
        }
        catch (System.Exception ex)
        {
            Debug.LogError("❌ Failed to parse finish response: " + ex.Message);
            Debug.Log("Raw JSON: " + responseText);
            if (statusText) statusText.text = "⚠️ Error parsing response.";
        }
    }
}
