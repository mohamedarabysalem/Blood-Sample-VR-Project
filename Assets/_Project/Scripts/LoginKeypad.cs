using UnityEngine;
using UnityEngine.UI;

// 3×4 keypad for the login page. Wires its child buttons by name at runtime:
// "Key_0".."Key_9" → digit, "Key_Back" → delete, "Key_Enter" → log in.
public class LoginKeypad : MonoBehaviour
{
    [SerializeField] private LoginMenu loginMenu;

    private void Awake()
    {
        foreach (var button in GetComponentsInChildren<Button>(true))
        {
            string key = button.gameObject.name;
            if (key == "Key_Back") button.onClick.AddListener(loginMenu.Backspace);
            else if (key == "Key_Enter") button.onClick.AddListener(loginMenu.LoginButton);
            else if (key.StartsWith("Key_") && int.TryParse(key.Substring(4), out int digit))
                button.onClick.AddListener(() => loginMenu.AddDigit(digit));
        }
    }
}
