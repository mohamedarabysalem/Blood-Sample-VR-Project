using RTLTMPro;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Login page (welcomeMenu > Content_0). On success shows the welcome page (Content_1).
// The trainee code is 6 digits, typed on the keypad (LoginKeypad).
public class LoginMenu : MonoBehaviour
{
    public const int CodeLength = 6;

    [SerializeField] private AlAmadApi api;
    [SerializeField] private TMP_InputField codeInput;
    [SerializeField] private RTLTextMeshPro statusText;
    [SerializeField] private Button loginButton;
    [SerializeField] private GameObject loginContent;
    [SerializeField] private GameObject nextContent;

    private bool busy;

    private void Start()
    {
        statusText.text = "";
        codeInput.text = "";

        // Already logged in (e.g. after RestartExp reloaded the scene): skip the login page.
        if (AlAmadApi.IsLoggedIn) ShowNext();
    }

    // Keypad digit key.
    public void AddDigit(int digit)
    {
        if (busy || codeInput.text.Length >= CodeLength) return;
        codeInput.text += digit.ToString();
        statusText.text = "";
    }

    // Keypad ⌫ key.
    public void Backspace()
    {
        if (busy || codeInput.text.Length == 0) return;
        codeInput.text = codeInput.text.Substring(0, codeInput.text.Length - 1);
        statusText.text = "";
    }

    public void LoginButton()
    {
        if (busy) return;
        string code = codeInput.text.Trim();
        if (code.Length != CodeLength)
        {
            statusText.text = "الرجاء إدخال رقم المتدرب (6 أرقام)";
            return;
        }

        busy = true;
        loginButton.interactable = false;
        statusText.text = "جاري تسجيل الدخول...";

        api.Login(code, (ok, errorMessage) =>
        {
            busy = false;
            loginButton.interactable = true;
            if (ok) ShowNext();
            else statusText.text = errorMessage;
        });
    }

    private void ShowNext()
    {
        statusText.text = "";
        loginContent.SetActive(false);
        nextContent.SetActive(true);
    }
}
