using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Networking;
using Newtonsoft.Json;
using TMPro;
using UnityEngine.SceneManagement;
using BNG;
public class VrApiLogin : MonoBehaviour
{
    [Header("UI References")]
    public TMP_InputField emailInput;
    public TMP_InputField passwordInput;
    public UnityEngine.UI.Button loginButton;
    public TextMeshProUGUI statusText;
    public BNG.SceneLoader loader;
    private const string LoginUrl = "https://dashboard.al-amad.com.sa/api/vr/login";

    [System.Serializable]
    public class LoginRequest
    {
        public string email;
        public string password;
        public LoginRequest(string email, string password)
        {
            this.email = email;
            this.password = password;
        }
    }

    [System.Serializable]
    public class User
    {
        public int id;
        public string name;
        public string email;
        public string role;
        public string status;
        public bool email_verified;
    }

    [System.Serializable]
    public class Organization
    {
        public int id;
        public string name;
        public string subscription_expires_at;
    }

    [System.Serializable]
    public class Cohort
    {
        public int id;
        public string name;
    }

    [System.Serializable]
    public class Experiment
    {
        public int id;
        public string title;
        public string status;
    }

    [System.Serializable]
    public class LoginResponse
    {
        public string token;
        public string token_type;
        public List<string> abilities;
        public User user;
        public Organization organization;
        public List<Cohort> cohorts;
        public List<Experiment> experiments;
    }


    public void OnLoginButtonClicked()
    {
        string email = emailInput.text.Trim();
        string password = passwordInput.text.Trim();

        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
        {
            statusText.text = "⚠️ Please enter both email and password.";
            return;
        }

        statusText.text = "⏳ Logging in...";
        StartCoroutine(Login(email, password));
    }

    public IEnumerator Login(string email, string password)
    {
        var body = new LoginRequest(email, password);
        string jsonBody = JsonConvert.SerializeObject(body);

        var request = new UnityWebRequest(LoginUrl, "POST");
        byte[] bodyRaw = System.Text.Encoding.UTF8.GetBytes(jsonBody);
        request.uploadHandler = new UploadHandlerRaw(bodyRaw);
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");
        request.timeout = 15;

        yield return request.SendWebRequest();

#if UNITY_2020_1_OR_NEWER
        bool hasError = request.result == UnityWebRequest.Result.ConnectionError || request.result == UnityWebRequest.Result.ProtocolError;
#else
        bool hasError = request.isNetworkError || request.isHttpError;
#endif

        if (hasError)
        {
            statusText.text = $"❌ Login failed: {request.responseCode}";
            Debug.LogError($"Login failed: {request.responseCode} - {request.error}");
            Debug.LogError("Response: " + request.downloadHandler.text);
            yield break;
        }

        string responseText = request.downloadHandler.text;
        Debug.Log("Raw response: " + responseText);

        try
        {
            var response = JsonConvert.DeserializeObject<LoginResponse>(responseText);

            if (response != null && !string.IsNullOrEmpty(response.token))
            {
                statusText.text = $"✅ Welcome {response.user.name}";
                Debug.Log("✅ Login successful!");
                Debug.Log("Token: " + response.token);
                PlayerPrefs.SetString("auth_token", response.token);
                PlayerPrefs.SetString("token_type", response.token_type);
                if (response.experiments != null && response.experiments.Count > 0)
                {
                    int experimentId = response.experiments[0].id;
                    PlayerPrefs.SetInt("experiment_id", experimentId);
                    Debug.Log("🧪 Experiment ID: " + experimentId);
                }
                else
                {
                    Debug.LogWarning("⚠️ No experiments found in response.");
                }
                loader.LoadScene("Intro");

            }
            else
            {
                statusText.text = "⚠️ Invalid login response.";
            }
        }
        catch (System.Exception ex)
        {
            statusText.text = "⚠️ Failed to parse response.";
            Debug.LogError("Failed to parse login response: " + ex.Message);
            Debug.Log("Raw JSON: " + responseText);
        }
    }
}
