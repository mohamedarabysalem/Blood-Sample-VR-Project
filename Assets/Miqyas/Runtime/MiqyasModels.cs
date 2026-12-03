using System;

namespace AlAmad.Miqyas
{
    // ---- On-device config file (optional): Application.persistentDataPath/miqyas.json ----
    // { "apiKey": "miq_xapi_...", "baseUrl": "https://miqyas.al-amad.com.sa" }
    [Serializable] public class MiqyasConfigFile { public string apiKey; public string baseUrl; }

    // ---- Verify-trainee response ----
    [Serializable] public class MiqyasExperiment { public string slug; public string title_ar; public string title_en; }
    [Serializable] public class MiqyasTrainee { public string code; public string name; }
    [Serializable] public class MiqyasOrganization { public string name; public string number; }

    /// <summary>
    /// Live-session context, returned by the verify call ONLY when the trainee has joined an
    /// open QR session (server extension, pending Al-Amad approval as of 2026-10-11). Maps 1:1
    /// to the xAPI context fields.
    /// </summary>
    [Serializable]
    public class MiqyasLiveSession
    {
        public string registration;   // -> context.registration
        public string program_id;     // -> extensions/program-id
        public string enrollment_id;  // -> extensions/enrollment-id
        public string station;        // "ALL" or "S0".."S7" (verified live 2026-10-12; NOT "station_key")
        public string title;

        public bool IsValid =>
            !string.IsNullOrEmpty(registration) &&
            !string.IsNullOrEmpty(program_id) &&
            !string.IsNullOrEmpty(enrollment_id);

        /// <summary>Whether this session's station accepts statements for the given scene.</summary>
        public bool AcceptsScene(string sceneId) =>
            string.IsNullOrEmpty(station) || station == "ALL" || station == sceneId;
    }

    [Serializable]
    public class MiqyasTraineeLookup
    {
        public bool found;
        public MiqyasTrainee trainee;
        public MiqyasOrganization organization;
        public MiqyasExperiment[] experiments;
        public MiqyasLiveSession live_session; // null unless in an open live session
        public string message;
    }

    // ---- Attempts response ----
    [Serializable] public class MiqyasAttemptResultItem { public int index; public bool ok; public string attempt_id; public string message; }
    [Serializable] public class MiqyasAttemptResponse { public int accepted; public int rejected; public MiqyasAttemptResultItem[] results; }

    // ---- xAPI response ----
    [Serializable] public class MiqyasXapiResultItem { public string statementId; public string status; public string reason; }
    [Serializable]
    public class MiqyasXapiResponse
    {
        public string status;   // processed | mixed | rejected
        public int accepted;
        public int duplicates;
        public int unmatched;
        public int rejected;
        public MiqyasXapiResultItem[] results;
    }
}
