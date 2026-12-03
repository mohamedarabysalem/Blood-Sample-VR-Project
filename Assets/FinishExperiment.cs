using AlAmad.Miqyas;
using TMPro;
using UnityEngine;

public class FinishExperiment : MonoBehaviour
{
    public TextMeshProUGUI statusText;

    // Safety awards 30 points and tool preparation awards up to 60.
    [SerializeField, Min(1f)] private float maxScore = 90f;
    private bool submitted;

    private void Start()
    {
        FinishCurrentExperiment(ScoreDataHolder.score);
    }

    public void FinishCurrentExperiment(float score)
    {
        if (submitted) return;
        var client = MiqyasClient.Instance;
        if (client == null || string.IsNullOrEmpty(client.AttemptExternalId))
        {
            if (statusText) statusText.text = "لا توجد محاولة مفتوحة";
            return;
        }

        submitted = true;
        float result = Mathf.Clamp(score, 0, maxScore);
        float duration = Mathf.Max(0, Time.realtimeSinceStartup - StartExperiment.StartedAt);
        MiqyasXapi.Instance?.ExperienceCompleted(result, maxScore, duration);
        client.FinishAttempt(result, maxScore,
            onOk: () => {
                if (statusText) statusText.text = $"تم إرسال النتيجة ({result}/{maxScore})";
            },
            onErr: message => {
                if (statusText) statusText.text = message;
                Debug.LogWarning("[Miqyas] Finish attempt: " + message);
            });
    }
}
