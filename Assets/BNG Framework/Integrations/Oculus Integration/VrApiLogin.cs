using System.Globalization;
using AlAmad.Miqyas;
using RTLTMPro;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class VrApiLogin : MonoBehaviour
{
    private const int CodeLength = 6;

    public TMP_InputField emailInput;
    public TMP_InputField passwordInput;
    public Button loginButton;
    public TextMeshProUGUI statusText;
    public BNG.SceneLoader loader;

    [SerializeField] private TMP_FontAsset statusFont;

    private bool verifying;

    private void Awake()
    {
        emailInput.contentType = TMP_InputField.ContentType.IntegerNumber;
        emailInput.characterLimit = CodeLength;
        emailInput.text = "";
        if (emailInput.placeholder is TMP_Text label)
        {
            SetArabicText(label, "رمز المتدرب");
        }

        passwordInput.gameObject.SetActive(false);
    }

    public void OnLoginButtonClicked()
    {
        if (verifying) return;

        string code = emailInput.text.Trim();
        if (code.Length != CodeLength)
        {
            ShowStatus("أدخل رمز المتدرب المكون من ٦ أرقام");
            return;
        }

        var client = MiqyasClient.Instance;
        if (!client || string.IsNullOrWhiteSpace(client.apiKey))
        {
            ShowStatus("إعدادات مقياس غير متاحة");
            return;
        }

        var digits = code.ToCharArray();
        for (int i = 0; i < digits.Length; i++)
        {
            int digit = CharUnicodeInfo.GetDecimalDigitValue(digits[i]);
            if (digit < 0)
            {
                ShowStatus("رمز المتدرب يقبل الأرقام فقط");
                return;
            }
            digits[i] = (char)('0' + digit);
        }

        verifying = true;
        loginButton.interactable = false;
        ShowStatus("جاري التحقق من رمز المتدرب");
        client.VerifyTrainee(new string(digits),
            onOk: _ =>
            {
                ScoreDataHolder.score = 0;
                loader.LoadScene("Intro");
            },
            onErr: message =>
            {
                verifying = false;
                loginButton.interactable = true;
                ShowStatus(message);
            });
    }

    private void ShowStatus(string message)
    {
        statusText.font = statusFont;
        SetArabicText(statusText, message);
    }

    private static void SetArabicText(TMP_Text text, string value)
    {
        if (text is RTLTextMeshPro)
        {
            text.text = value;
            return;
        }

        var shaped = new FastStringBuilder(value.Length);
        RTLSupport.FixRTL(value, shaped, farsi: false, preserveNumbers: true);
        shaped.Reverse();
        text.isRightToLeftText = true;
        text.text = shaped.ToString();
    }
}
