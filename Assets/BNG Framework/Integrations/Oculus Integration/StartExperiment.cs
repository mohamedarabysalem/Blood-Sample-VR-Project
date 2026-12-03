using AlAmad.Miqyas;
using TMPro;
using UnityEngine;

public class StartExperiment : MonoBehaviour
{
    public TextMeshProUGUI statusText;
    public static float StartedAt { get; private set; }

    private void Start()
    {
        StartExperimentAttempt(5);
    }

    public void StartExperimentAttempt(int experimentId)
    {
        var client = MiqyasClient.Instance;
        if (client == null || client.CurrentTrainee == null)
        {
            if (statusText) statusText.text = "سجّل الدخول للمتابعة";
            return;
        }

        if (!string.IsNullOrEmpty(client.AttemptExternalId)) return;

        StartedAt = Time.realtimeSinceStartup;
        client.StartAttempt(
            onOk: () => {
                if (statusText) statusText.text = "بدأت تجربة سحب الدم";
                MiqyasXapi.Instance?.ExperienceStarted("تجربة سحب الدم");
            },
            onErr: message => {
                if (statusText) statusText.text = message;
                Debug.LogWarning("[Miqyas] Start attempt: " + message);
            });
    }
}
