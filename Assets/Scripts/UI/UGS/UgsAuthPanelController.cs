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

        private const int AuthTimeoutMilliseconds = 15000;

        private readonly UgsAuthService _auth = new UgsAuthService();
        private bool _busy;

        private void Awake()
        {
            if (signUpBtn != null)
            {
                signUpBtn.onClick.RemoveListener(OnSignUpClicked);
                signUpBtn.onClick.AddListener(OnSignUpClicked);
            }

            if (signInBtn != null)
            {
                signInBtn.onClick.RemoveListener(OnSignInClicked);
                signInBtn.onClick.AddListener(OnSignInClicked);
            }

            if (anonymousBtn != null)
            {
                anonymousBtn.onClick.RemoveListener(OnAnonymousClicked);
                anonymousBtn.onClick.AddListener(OnAnonymousClicked);
            }

            _auth.SignedIn += OnSignedIn;
            _auth.SignInFailed += OnSignInFailed;
            _auth.DisplayNameChanged += OnDisplayNameChanged;
        }

        private void OnDestroy()
        {
            if (signUpBtn != null) signUpBtn.onClick.RemoveListener(OnSignUpClicked);
            if (signInBtn != null) signInBtn.onClick.RemoveListener(OnSignInClicked);
            if (anonymousBtn != null) anonymousBtn.onClick.RemoveListener(OnAnonymousClicked);
            _auth.SignedIn -= OnSignedIn;
            _auth.SignInFailed -= OnSignInFailed;
            _auth.DisplayNameChanged -= OnDisplayNameChanged;
        }

        private void OnSignUpClicked() => _ = SignUpAsync();
        private void OnSignInClicked() => _ = SignInAsync();
        private void OnAnonymousClicked() => _ = SignInAnonymousAsync();

        private void OnSignedIn() => SetStatus($"Signed in: {_auth.PlayerId}");
        private void OnSignInFailed(string msg) => SetStatus($"Auth failed: {msg}");
        private void OnDisplayNameChanged(string name) => SetStatus($"Name: {name}");

        private void SetButtonsInteractable(bool interactable)
        {
            if (signUpBtn != null) signUpBtn.interactable = interactable;
            if (signInBtn != null) signInBtn.interactable = interactable;
            if (anonymousBtn != null) anonymousBtn.interactable = interactable;
        }

        private static async Task<bool> AwaitWithTimeout(Task<bool> operation)
        {
            Task completed = await Task.WhenAny(operation, Task.Delay(AuthTimeoutMilliseconds));
            if (completed != operation)
            {
                _ = operation.ContinueWith(t => { Exception ignored = t.Exception; },
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
                return false;
            }

            return await operation;
        }

        public async Task SignUpAsync()
        {
            if (_busy) return;
            _busy = true;
            SetButtonsInteractable(false);
            try
            {
                SetStatus("Signing up...");
                string user = usernameInput != null ? usernameInput.text : "";
                string pass = passwordInput != null ? passwordInput.text : "";
                bool ok = await AwaitWithTimeout(_auth.SignUpWithUsernamePasswordAsync(user, pass));
                if (ok) await TrySetDisplayName();
                SetStatus(ok ? "Sign up OK" : "Sign up failed");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[UgsAuthPanelController] Sign up failed: {ex}");
                SetStatus("Sign up failed");
            }
            finally
            {
                _busy = false;
                SetButtonsInteractable(true);
            }
        }

        public async Task SignInAsync()
        {
            if (_busy) return;
            _busy = true;
            SetButtonsInteractable(false);
            try
            {
                SetStatus("Signing in...");
                string user = usernameInput != null ? usernameInput.text : "";
                string pass = passwordInput != null ? passwordInput.text : "";
                bool ok = await AwaitWithTimeout(_auth.SignInWithUsernamePasswordAsync(user, pass));
                if (ok) await TrySetDisplayName();
                SetStatus(ok ? "Sign in OK" : "Sign in failed");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[UgsAuthPanelController] Sign in failed: {ex}");
                SetStatus("Sign in failed");
            }
            finally
            {
                _busy = false;
                SetButtonsInteractable(true);
            }
        }

        public async Task SignInAnonymousAsync()
        {
            if (_busy) return;
            _busy = true;
            SetButtonsInteractable(false);
            try
            {
                SetStatus("Signing in anonymously...");
                bool ok = await AwaitWithTimeout(_auth.SignInAnonymouslyAsync());
                if (ok) await TrySetDisplayName();
                SetStatus(ok ? "Anonymous sign in OK" : "Anonymous sign in failed");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[UgsAuthPanelController] Anonymous sign in failed: {ex}");
                SetStatus("Anonymous sign in failed");
            }
            finally
            {
                _busy = false;
                SetButtonsInteractable(true);
            }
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