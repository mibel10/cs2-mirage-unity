using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using CS2Prototype.Network.UGS.Auth;

namespace CS2Prototype.UI.UGS
{
    public class UgsAuthPanelController : MonoBehaviour
    {
        [Header("UI")]
        public InputField usernameInput;
        public InputField passwordInput;
        public InputField displayNameInput;
        public Button signUpBtn;
        public Button signInBtn;
        public Button anonymousBtn;
        public Text statusText;

        private readonly UgsAuthService _auth = new UgsAuthService();

        private void Awake()
        {
            if (signUpBtn != null) signUpBtn.onClick.AddListener(() => _ = SignUpAsync());
            if (signInBtn != null) signInBtn.onClick.AddListener(() => _ = SignInAsync());
            if (anonymousBtn != null) anonymousBtn.onClick.AddListener(() => _ = SignInAnonymousAsync());
            _auth.SignedIn += () => SetStatus($"Signed in: {_auth.PlayerId}");
            _auth.SignInFailed += msg => SetStatus($"Auth failed: {msg}");
            _auth.DisplayNameChanged += name => SetStatus($"Name: {name}");
        }

        public async Task SignUpAsync()
        {
            SetStatus("Signing up...");
            string user = usernameInput != null ? usernameInput.text : "";
            string pass = passwordInput != null ? passwordInput.text : "";
            bool ok = await _auth.SignUpWithUsernamePasswordAsync(user, pass);
            if (ok) await TrySetDisplayName();
            SetStatus(ok ? "Sign up OK" : "Sign up failed");
        }

        public async Task SignInAsync()
        {
            SetStatus("Signing in...");
            string user = usernameInput != null ? usernameInput.text : "";
            string pass = passwordInput != null ? passwordInput.text : "";
            bool ok = await _auth.SignInWithUsernamePasswordAsync(user, pass);
            if (ok) await TrySetDisplayName();
            SetStatus(ok ? "Sign in OK" : "Sign in failed");
        }

        public async Task SignInAnonymousAsync()
        {
            SetStatus("Signing in anonymously...");
            bool ok = await _auth.SignInAnonymouslyAsync();
            if (ok) await TrySetDisplayName();
            SetStatus(ok ? "Anonymous sign in OK" : "Anonymous sign in failed");
        }

        private async Task TrySetDisplayName()
        {
            if (displayNameInput == null) return;
            string name = displayNameInput.text;
            if (!string.IsNullOrWhiteSpace(name))
                await _auth.SetDisplayNameAsync(name);
        }

        private void SetStatus(string msg)
        {
            Debug.Log($"[UgsAuthPanelController] {msg}");
            if (statusText != null) statusText.text = msg;
        }
    }
}