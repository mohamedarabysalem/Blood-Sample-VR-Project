using UnityEngine;
using AlAmad.Miqyas;

/// <summary>
/// Example flow. NOT auto-run — attach to a GameObject and call RunDemo(), or copy the pieces
/// into your own experience controller. Assumes MiqyasClient and MiqyasXapi components exist in
/// the scene and are configured (Inspector or miqyas.json).
/// </summary>
public class MiqyasExample : MonoBehaviour
{
    [Tooltip("6-digit trainee code to verify in the demo.")]
    public string traineeCode = "100001";

    public void RunDemo()
    {
        MiqyasClient.Instance.VerifyTrainee(traineeCode, OnVerified, OnError);
    }

    void OnVerified(MiqyasTraineeLookup lookup)
    {
        Debug.Log($"Welcome {lookup.trainee.name} ({lookup.trainee.code}). " +
                  $"Live session: {(MiqyasClient.Instance.InLiveSession ? "yes" : "no — xAPI runs in test mode")}");

        // 1) REST: open the attempt (this is the score source of truth).
        MiqyasClient.Instance.StartAttempt(
            onOk: () => Debug.Log("Attempt started"),
            onErr: OnError);

        // 2) xAPI: live-session evidence (counts live; otherwise sent as test-event).
        var x = MiqyasXapi.Instance;
        x.ExperienceStarted("تجربة اختبار الوصول");

        x.SceneStarted("S1", "التعريف");
        x.ItemAttempted("S1", "question-01", response: "answer-a", correct: true, responseMs: 3200, attemptNumber: 1);
        x.ItemAttempted("S1", "question-02", response: "answer-c", correct: false, responseMs: 5100, attemptNumber: 1);
        x.HintUsed("S1", "question-02");
        x.ItemAttempted("S1", "question-02", response: "answer-b", correct: true, responseMs: 2600, attemptNumber: 2);
        x.SceneCompleted("S1", completedCount: 2, requiredCount: 3);

        // ... more scenes S2..S6 ...

        // 3) End of run: send the completion statement AND the REST score.
        float score = 8f, max = 10f;
        x.ExperienceCompleted(score, max, durationSeconds: 540, lastScene: "S7");

        MiqyasClient.Instance.FinishAttempt(
            score, max, completed: true,
            metricsJson: "{\"mistakes\":1,\"duration_seconds\":540}",
            onOk: () => Debug.Log("Score saved"),
            onErr: OnError);

        // Tip: in a live session, let MiqyasXapi finish flushing before the trainer closes the
        // session. x.PendingCount reaches 0 when everything has been acknowledged.
    }

    void OnError(string msg) => Debug.LogError("[MiqyasExample] " + msg);
}
