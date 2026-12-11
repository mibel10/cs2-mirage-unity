using System;
using UnityEngine;
using UnityEngine.UI;

namespace CS2Prototype.UI.UGS
{
    public class MatchFoundPanelController : MonoBehaviour
    {
        [Header("Root")]
        [SerializeField] private GameObject panelRoot;

        [Header("Texts")]
        [SerializeField] private Text titleText;
        [SerializeField] private Text statusText;
        [SerializeField] private Text timerText;
        [SerializeField] private Text acceptButtonText;

        [Header("Buttons")]
        [SerializeField] private Button acceptButton;
        [SerializeField] private Button declineButton;

        [Header("Timer Visual")]
        [SerializeField] private Image timerFillImage;

        [Header("Config")]
        [SerializeField] private float defaultAcceptTimeoutSeconds = 10f;

        public event Action Accepted;
        public event Action Declined;
        public event Action TimerExpired;

        private float _timeRemaining;
        private float _timerDuration;
        private int _acceptedPlayers;
        private int _totalPlayers;
        private bool _hasAccepted;
        private bool _finished;
        private bool _timerRunning;
        private bool _visible;

        public bool IsVisible => _visible && panelRoot != null && panelRoot.activeSelf;
        public bool HasAccepted => _hasAccepted;
        public float TimeRemaining => _timeRemaining;
        public int AcceptedPlayers => _acceptedPlayers;
        public int TotalPlayers => _totalPlayers;

        private void Awake()
        {
            if (acceptButton != null)
            {
                acceptButton.onClick.RemoveListener(OnAcceptClicked);
                acceptButton.onClick.AddListener(OnAcceptClicked);
            }

            if (declineButton != null)
            {
                declineButton.onClick.RemoveListener(OnDeclineClicked);
                declineButton.onClick.AddListener(OnDeclineClicked);
            }

            if (panelRoot != null)
            {
                _visible = panelRoot.activeSelf;
            }
        }

        private void OnDestroy()
        {
            if (acceptButton != null)
            {
                acceptButton.onClick.RemoveListener(OnAcceptClicked);
            }

            if (declineButton != null)
            {
                declineButton.onClick.RemoveListener(OnDeclineClicked);
            }
        }

        private void Update()
        {
            if (!_visible || !_timerRunning || _hasAccepted)
            {
                return;
            }

            _timeRemaining -= Time.unscaledDeltaTime;
            if (_timeRemaining <= 0f)
            {
                _timeRemaining = 0f;
                _timerRunning = false;
                RefreshTimerUI();
                HandleTimerExpired();
                return;
            }

            RefreshTimerUI();
        }

        public void Show(int acceptedPlayers = 0, int totalPlayers = 10, float timeoutSeconds = -1f)
        {
            _acceptedPlayers = Mathf.Max(0, acceptedPlayers);
            _totalPlayers = Mathf.Max(1, totalPlayers);
            _timerDuration = timeoutSeconds > 0f ? timeoutSeconds : Mathf.Max(0.1f, defaultAcceptTimeoutSeconds);
            _timeRemaining = _timerDuration;
            _hasAccepted = false;
            _finished = false;
            _timerRunning = true;
            _visible = true;

            if (panelRoot != null)
            {
                panelRoot.SetActive(true);
            }

            SetButtonsInteractable(true);
            RefreshAllUI();
        }

        public void Hide()
        {
            _visible = false;
            _timerRunning = false;

            if (panelRoot != null)
            {
                panelRoot.SetActive(false);
            }
        }

        public void SetAcceptedPlayers(int acceptedPlayers, int totalPlayers)
        {
            _acceptedPlayers = Mathf.Max(0, acceptedPlayers);
            _totalPlayers = Mathf.Max(1, totalPlayers);
            RefreshAcceptUI();
        }

        public void SetTimeRemaining(float seconds)
        {
            _timeRemaining = Mathf.Max(0f, seconds);
            if (_timerDuration < _timeRemaining)
            {
                _timerDuration = _timeRemaining;
            }

            RefreshTimerUI();

            if (_timeRemaining <= 0f && _timerRunning && !_hasAccepted)
            {
                _timerRunning = false;
                HandleTimerExpired();
            }
        }

        public void SetStatus(string message)
        {
            if (statusText != null)
            {
                statusText.text = message ?? string.Empty;
            }
        }

        public void OnAcceptClicked()
        {
            if (!_visible || _hasAccepted || _finished)
            {
                return;
            }

            _hasAccepted = true;
            _finished = true;
            _timerRunning = false;
            SetButtonsInteractable(false, keepDeclineDisabled: true);
            SetStatus("Entrada confirmada.");
            RefreshAcceptUI();
            Accepted?.Invoke();
        }

        public void OnDeclineClicked()
        {
            if (!_visible || _hasAccepted || _finished)
            {
                return;
            }

            _finished = true;
            _timerRunning = false;
            SetButtonsInteractable(false, keepDeclineDisabled: true);
            SetStatus("Partida recusada.");
            Declined?.Invoke();
        }

        private void HandleTimerExpired()
        {
            if (_hasAccepted || _finished)
            {
                return;
            }

            _finished = true;

            SetButtonsInteractable(false, keepDeclineDisabled: true);
            SetStatus("Tempo esgotado.");
            TimerExpired?.Invoke();
        }

        private void RefreshAllUI()
        {
            if (titleText != null)
            {
                titleText.text = "PARTIDA ENCONTRADA";
            }

            if (!_hasAccepted)
            {
                SetStatus("Aceite para entrar na partida.");
            }

            RefreshAcceptUI();
            RefreshTimerUI();
        }

        private void RefreshAcceptUI()
        {
            int accepted = Mathf.Clamp(_acceptedPlayers, 0, _totalPlayers);
            string label = _hasAccepted ? "ACEITO" : _totalPlayers == 1 ? "ACEITAR" : $"ACEITAR ({accepted}/{_totalPlayers})";

            if (acceptButtonText != null)
            {
                acceptButtonText.text = label;
            }
            else if (acceptButton != null)
            {
                Text buttonLabel = acceptButton.GetComponentInChildren<Text>();
                if (buttonLabel != null)
                {
                    buttonLabel.text = label;
                }
            }

            if (titleText != null)
            {
                titleText.text = "PARTIDA ENCONTRADA";
            }
        }

        private void RefreshTimerUI()
        {
            int seconds = Mathf.CeilToInt(Mathf.Max(0f, _timeRemaining));

            if (timerText != null)
            {
                timerText.text = seconds.ToString();
            }

            if (timerFillImage != null)
            {
                float normalized = _timerDuration > 0f ? Mathf.Clamp01(_timeRemaining / _timerDuration) : 0f;
                timerFillImage.fillAmount = normalized;
            }

            if (!_hasAccepted && acceptButtonText == null && acceptButton != null)
            {
                Text buttonLabel = acceptButton.GetComponentInChildren<Text>();
                if (buttonLabel != null)
                {
                    int accepted = Mathf.Clamp(_acceptedPlayers, 0, _totalPlayers);
                    buttonLabel.text = _totalPlayers == 1 ? "ACEITAR" : $"ACEITAR ({accepted}/{_totalPlayers})";
                }
            }
        }

        private void SetButtonsInteractable(bool interactable, bool keepDeclineDisabled = false)
        {
            if (acceptButton != null)
            {
                acceptButton.interactable = interactable;
            }

            if (declineButton != null)
            {
                declineButton.interactable = keepDeclineDisabled ? false : interactable;
            }
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            defaultAcceptTimeoutSeconds = Mathf.Max(0.1f, defaultAcceptTimeoutSeconds);
            if (_totalPlayers < 1)
            {
                _totalPlayers = Mathf.Max(1, _totalPlayers);
            }
        }
#endif
    }
}
