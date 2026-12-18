using System;
using CS2Prototype.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CS2Prototype.UI
{
    /// <summary>Own canvas only; does not edit, reparent or serialize the scene's HUD/menu.</summary>
    public sealed class PracticeTrainingPanel : MonoBehaviour
    {
        private static readonly Color PanelBg = new Color(0.04f, 0.07f, 0.10f, 0.985f);
        private static readonly Color HeaderBg = new Color(0.07f, 0.12f, 0.17f, 1f);
        private static readonly Color CardBg = new Color(0.08f, 0.13f, 0.18f, 0.96f);
        private static readonly Color CardBgAlt = new Color(0.06f, 0.10f, 0.15f, 0.96f);
        private static readonly Color ButtonBg = new Color(0.16f, 0.28f, 0.38f, 1f);
        private static readonly Color ButtonBgAlt = new Color(0.12f, 0.20f, 0.28f, 1f);
        private static readonly Color Accent = new Color(0.35f, 0.78f, 1f, 1f);
        private static readonly Color TextMain = new Color(0.92f, 0.96f, 1f, 1f);
        private static readonly Color TextMuted = new Color(0.70f, 0.79f, 0.87f, 1f);
        private static readonly Color Good = new Color(0.60f, 0.92f, 0.72f, 1f);

        private PracticeTrainingController owner;
        private Canvas canvas;
        private GameObject launcher;
        private GameObject modal;
        private GameObject classicPage;
        private GameObject utilityPage;
        private GameObject movementPage;
        private GameObject retakesPage;
        private GameObject sprayPage;
        private Font font;
        private Text map;
        private Text notice;
        private Text live;
        private Text utilityStatus;
        private Text saved;
        private Text kind;
        private Text strength;
        private Text movementStatus;
        private Text drill;
        private Text points;
        private InputField saveName;
        private Button saveButton;
        private GameObject closeSelection;
        private GameObject ownedEventSystem;
        private Text clutch;
        private Text movementComparison;
        private Text utilityComparison;
        private Text sprayProgress;
        private Text sprayComparison;
        private Button mirageRoute;
        private Text modeHint;
        private int count = 2;
        private int formation;
        private bool siteB;
        private bool alternate;
        private bool kit = true;
        private bool wasOpen;
        private float nextRefresh;

        public void Bind(PracticeTrainingController controller)
        {
            owner = controller;
            if (canvas != null)
                return;

            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 75;

            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            if (EventSystem.current == null && FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include) == null)
            {
                ownedEventSystem = new GameObject("Practice / input events", typeof(EventSystem), typeof(StandaloneInputModule));
                ownedEventSystem.transform.SetParent(transform, false);
            }

            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            BuildLauncher();
            BuildModal();
            Show(false, false);
        }

        private void BuildLauncher()
        {
            Button launchButton = MakeButton(transform, "PracticeTools", "TREINOS  [F9]", 0f, 0f, 220f, 46f, () => owner.SetPanelOpen(true), ButtonBg);
            launcher = launchButton.gameObject;
            RectTransform launchRect = (RectTransform)launcher.transform;
            launchRect.anchorMin = launchRect.anchorMax = launchRect.pivot = new Vector2(1f, 1f);
            launchRect.anchoredPosition = new Vector2(-22f, -146f);
            StyleButtonLabel(launchButton, 16, FontStyle.Bold);

            live = MakeText(transform, "PracticeLive", string.Empty, 15, FontStyle.Normal, TextAnchor.UpperRight, TextMain);
            RectTransform liveRect = live.rectTransform;
            liveRect.anchorMin = liveRect.anchorMax = liveRect.pivot = new Vector2(1f, 1f);
            liveRect.anchoredPosition = new Vector2(-22f, -198f);
            liveRect.sizeDelta = new Vector2(430f, 96f);
            live.horizontalOverflow = HorizontalWrapMode.Wrap;
            live.verticalOverflow = VerticalWrapMode.Overflow;
        }

        private void BuildModal()
        {
            modal = MakePanel(transform, "PracticeModal", 0f, 0f, 1120f, 664f, PanelBg);
            RectTransform rect = (RectTransform)modal.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            AddOutline(modal, new Color(0.24f, 0.42f, 0.58f, 0.9f));

            GameObject header = MakePanel(modal.transform, "Header", 0f, 0f, 1120f, 74f, HeaderBg);
            ((RectTransform)header.transform).anchoredPosition = new Vector2(0f, 0f);
            MakeLabel(modal.transform, "Title", "PRÁTICA OFFLINE", 28, FontStyle.Bold, 26f, 14f, 620f, 36f, TextMain);
            MakeLabel(modal.transform, "Subtitle", "Treinos locais, sem rede, sem ranking e sem alterar a física/armas da partida.", 15, FontStyle.Normal, 26f, 46f, 760f, 24f, TextMuted);
            closeSelection = MakeButton(modal.transform, "Close", "VOLTAR AO MUNDO  [F9]", 844f, 18f, 250f, 40f, () => owner.SetPanelOpen(false), ButtonBgAlt).gameObject;
            StyleButtonLabel(closeSelection.GetComponent<Button>(), 15, FontStyle.Bold);

            MakeLabel(modal.transform, "Safety", "Atalhos: F6 modo  •  F7 dificuldade/ajuste  •  F8 reiniciar/recuperar  •  F9 abrir/fechar painel", 14, FontStyle.Normal, 26f, 84f, 1068f, 22f, TextMuted);

            // Map row
            GameObject mapRow = MakePanel(modal.transform, "MapRow", 26f, 112f, 1068f, 54f, CardBg);
            MakeButton(mapRow.transform, "PreviousMap", "< MAPA", 12f, 9f, 128f, 36f, () => owner.CycleMap(-1), ButtonBgAlt);
            map = MakeLabel(mapRow.transform, "Map", string.Empty, 22, FontStyle.Bold, 156f, 10f, 756f, 34f, TextMain);
            map.alignment = TextAnchor.MiddleCenter;
            MakeButton(mapRow.transform, "NextMap", "MAPA >", 928f, 9f, 128f, 36f, () => owner.CycleMap(1), ButtonBgAlt);

            // Workspace tabs
            MakeButton(modal.transform, "ClassicTab", "DESAFIOS ORIGINAIS", 26f, 176f, 196f, 42f, () => owner.ChooseWorkspace(PracticeTrainingWorkspace.Classic), ButtonBg);
            MakeButton(modal.transform, "UtilitiesTab", "UTILITÁRIOS", 232f, 176f, 160f, 42f, () => owner.ChooseWorkspace(PracticeTrainingWorkspace.Utilities), ButtonBg);
            MakeButton(modal.transform, "MovementTab", "MOVIMENTO", 402f, 176f, 160f, 42f, () => owner.ChooseWorkspace(PracticeTrainingWorkspace.Movement), ButtonBg);
            MakeButton(modal.transform, "RetakesTab", "RETAKE / CLUTCH", 572f, 176f, 190f, 42f, () => owner.ChooseWorkspace(PracticeTrainingWorkspace.Retakes), ButtonBg);
            MakeButton(modal.transform, "SprayTab", "SPRAY", 772f, 176f, 120f, 42f, () => owner.ChooseWorkspace(PracticeTrainingWorkspace.Spray), ButtonBg);
            modeHint = MakeLabel(modal.transform, "ModeHint", string.Empty, 14, FontStyle.Normal, 902f, 182f, 190f, 30f, TextMuted);
            modeHint.alignment = TextAnchor.MiddleRight;

            BuildClassicPage();
            BuildUtilityPage();
            BuildMovementPage();
            BuildRetakesPage();
            BuildSprayPage();

            // Footer
            GameObject footer = MakePanel(modal.transform, "Footer", 26f, 548f, 1068f, 96f, CardBgAlt);
            notice = MakeLabel(footer.transform, "Notice", string.Empty, 16, FontStyle.Normal, 16f, 10f, 790f, 76f, TextMain);
            notice.horizontalOverflow = HorizontalWrapMode.Wrap;
            notice.verticalOverflow = VerticalWrapMode.Truncate;
            MakeButton(footer.transform, "Restart", "REINICIAR / RECUPERAR", 822f, 24f, 230f, 48f, () => owner.RunInWorld(owner.Restart), new Color(0.24f, 0.40f, 0.30f, 1f));
        }

        private void BuildClassicPage()
        {
            classicPage = MakePanel(modal.transform, "ClassicPage", 26f, 228f, 1068f, 306f, CardBg);
            MakeSection(classicPage.transform, "Desafios originais", "Arena clássica com alvos e circuito. A média exibida é o tempo observado até acertar o alvo, não latência de hardware.");
            MakeLabel(classicPage.transform, "ClassicTip", "Dica: use F6 para alternar desafio, F7 para dificuldade e F8 para reiniciar rapidamente.", 15, FontStyle.Normal, 20f, 72f, 1028f, 26f, TextMuted);

            MakeButton(classicPage.transform, "Reflex", "REFLEXO  •  30 s", 20f, 132f, 322f, 52f, () => owner.StartClassic(TrainingChallengeType.Reflex30s, Difficulty()), ButtonBg);
            MakeButton(classicPage.transform, "Precision", "PRECISÃO  •  30 s", 372f, 132f, 322f, 52f, () => owner.StartClassic(TrainingChallengeType.PrecisionSmall, Difficulty()), ButtonBg);
            MakeButton(classicPage.transform, "Course", "CIRCUITO ORIGINAL", 724f, 132f, 322f, 52f, () => owner.StartClassic(TrainingChallengeType.MovementCourse, Difficulty()), ButtonBg);
            MakeButton(classicPage.transform, "Difficulty", "ALTERAR DIFICULDADE  [F7]", 20f, 210f, 322f, 46f, () =>
            {
                TrainingArenaController arena = owner.Game.ClassicPractice;
                owner.StartClassic(arena != null ? arena.ActiveChallenge : TrainingChallengeType.Reflex30s, (Difficulty() + 1) % 3);
            }, ButtonBgAlt);
            MakeLabel(classicPage.transform, "ClassicFooter", "Os desafios originais ficam disponíveis no mapa ARENA DE TREINO.", 15, FontStyle.Normal, 372f, 224f, 674f, 28f, TextMuted);
        }

        private void BuildUtilityPage()
        {
            utilityPage = MakePanel(modal.transform, "UtilityPage", 26f, 228f, 1068f, 306f, CardBg);
            MakeSection(utilityPage.transform, "Utilitários", "Marque um alvo no mundo, lance de uma posição apoiada e compare a detonação com o ponto desejado.");

            Button typeButton = MakeButton(utilityPage.transform, "Type", string.Empty, 20f, 84f, 240f, 38f, () => owner.Utilities.CycleType(), ButtonBg);
            kind = typeButton.GetComponentInChildren<Text>();
            StyleButtonLabel(typeButton, 15, FontStyle.Bold);

            Button intensityButton = MakeButton(utilityPage.transform, "Intensity", string.Empty, 274f, 84f, 240f, 38f, () => owner.Utilities.CycleIntensity(), ButtonBg);
            strength = intensityButton.GetComponentInChildren<Text>();
            StyleButtonLabel(intensityButton, 15, FontStyle.Bold);

            MakeButton(utilityPage.transform, "MarkTarget", "MARCAR ALVO / FECHAR", 530f, 84f, 250f, 38f, () => owner.RunInWorld(() => owner.Utilities.MarkTarget()), ButtonBgAlt);
            MakeButton(utilityPage.transform, "Throw", "LANÇAR / FECHAR", 796f, 84f, 252f, 38f, () => owner.RunInWorld(() => owner.Utilities.ThrowSelected()), new Color(0.24f, 0.40f, 0.30f, 1f));

            saveName = MakeInput(utilityPage.transform, "SaveName", 20f, 136f, 280f, 38f, "Nome do lançamento (opcional)");
            saveButton = MakeButton(utilityPage.transform, "Save", "SALVAR ÚLTIMO", 314f, 136f, 150f, 38f, () => owner.Utilities.SaveLast(saveName.text), ButtonBgAlt);
            MakeButton(utilityPage.transform, "SelectSaved", "PRÓXIMO SALVO", 478f, 136f, 150f, 38f, () => owner.Utilities.NextSaved(), ButtonBgAlt);
            MakeButton(utilityPage.transform, "DeleteSaved", "REMOVER SALVO", 642f, 136f, 150f, 38f, () => owner.Utilities.DeleteSelected(), new Color(0.42f, 0.22f, 0.24f, 1f));
            MakeButton(utilityPage.transform, "Replay", "REPETIR REAL / FECHAR", 806f, 136f, 242f, 38f, () => owner.RunInWorld(() => owner.Utilities.ReplaySelected()), ButtonBgAlt);

            saved = MakeLabel(utilityPage.transform, "Selected", string.Empty, 15, FontStyle.Normal, 20f, 184f, 1028f, 24f, TextMuted);
            utilityStatus = MakeLabel(utilityPage.transform, "Result", string.Empty, 17, FontStyle.Normal, 20f, 216f, 1028f, 42f, TextMain);
            utilityComparison = MakeLabel(utilityPage.transform, "Comparison", string.Empty, 14, FontStyle.Normal, 20f, 262f, 1028f, 34f, TextMuted);
            MakeLabel(utilityPage.transform, "UtilityHint", "Azul = tentativa observada. Dourado = gravação anterior. Objetivo: detonar até 2,5 m do ponto.", 14, FontStyle.Normal, 20f, 286f, 1028f, 18f, TextMuted);
        }

        private void BuildMovementPage()
        {
            movementPage = MakePanel(modal.transform, "MovementPage", 26f, 228f, 1068f, 306f, CardBg);
            MakeSection(movementPage.transform, "Movimento", "Monte um percurso no mapa e registre métricas reais de deslocamento, parada e entrada de canto.");

            Button drillButton = MakeButton(movementPage.transform, "Drill", string.Empty, 20f, 84f, 340f, 42f, () => owner.Movement.CycleDrill(), ButtonBg);
            drill = drillButton.GetComponentInChildren<Text>();
            StyleButtonLabel(drillButton, 15, FontStyle.Bold);

            MakeButton(movementPage.transform, "StartMarker", "MARCAR INÍCIO", 376f, 84f, 210f, 42f, () => owner.Movement.Mark(0), ButtonBgAlt);
            MakeButton(movementPage.transform, "CornerMarker", "MARCAR QUINA", 600f, 84f, 210f, 42f, () => owner.Movement.Mark(1), ButtonBgAlt);
            MakeButton(movementPage.transform, "EndMarker", "MARCAR CHEGADA", 824f, 84f, 224f, 42f, () => owner.Movement.Mark(2), ButtonBgAlt);

            points = MakeLabel(movementPage.transform, "Markers", string.Empty, 15, FontStyle.Normal, 20f, 140f, 500f, 24f, TextMuted);
            mirageRoute = MakeButton(movementPage.transform, "MirageBApps", "CARREGAR ROTA B APPS (MIRAGE)", 530f, 132f, 296f, 44f, () => owner.Movement.LoadMirageApartmentsRoute(), ButtonBgAlt);
            MakeButton(movementPage.transform, "BeginAttempt", "INICIAR / FECHAR", 842f, 132f, 206f, 44f, () => owner.StartMovementAttempt(), new Color(0.24f, 0.40f, 0.30f, 1f));

            movementStatus = MakeLabel(movementPage.transform, "Metrics", string.Empty, 17, FontStyle.Normal, 20f, 196f, 1028f, 52f, TextMain);
            movementComparison = MakeLabel(movementPage.transform, "Comparison", string.Empty, 14, FontStyle.Normal, 20f, 252f, 1028f, 42f, TextMuted);
        }

        private void BuildRetakesPage()
        {
            retakesPage = MakePanel(modal.transform, "RetakesPage", 26f, 228f, 1068f, 306f, CardBg);
            MakeSection(retakesPage.transform, "Retake / Clutch", "Cenário pós-plant com C4 plantada. Você e um aliado CT enfrentam Ts escondidos no bombsite.");

            MakeButton(retakesPage.transform, "StartRetake", "INICIAR RETAKE / FECHAR", 20f, 84f, 320f, 44f, () =>
            {
                owner.Game.SetRetakeSettings(RetakeSettings.ForDifficulty(owner.Game.CurrentRetakeSettings.difficulty));
                owner.RetryRetake();
            }, new Color(0.24f, 0.40f, 0.30f, 1f));
            MakeButton(retakesPage.transform, "CycleDifficulty", "ALTERAR DIFICULDADE", 356f, 84f, 320f, 44f, () => owner.CycleRetakeDifficulty(), ButtonBgAlt);
            MakeButton(retakesPage.transform, "StopRetake", "ENCERRAR RETAKE", 692f, 84f, 356f, 44f, () => owner.StopRetakes(), new Color(0.42f, 0.22f, 0.24f, 1f));

            clutch = MakeLabel(retakesPage.transform, "Clutch", string.Empty, 18, FontStyle.Bold, 20f, 146f, 1028f, 30f, TextMain);
            MakeLabel(retakesPage.transform, "ClutchHint", "Configure um clutch rápido e inicie sem sair do fluxo de treino.", 14, FontStyle.Normal, 20f, 176f, 1028f, 22f, TextMuted);

            MakeButton(retakesPage.transform, "Count", "INIMIGOS", 20f, 214f, 170f, 40f, () => count = count % 5 + 1, ButtonBgAlt);
            MakeButton(retakesPage.transform, "Site", "SITE", 204f, 214f, 120f, 40f, () => siteB = !siteB, ButtonBgAlt);
            MakeButton(retakesPage.transform, "Posts", "POSIÇÕES", 338f, 214f, 170f, 40f, () => formation = (formation + 1) % 4, ButtonBgAlt);
            MakeButton(retakesPage.transform, "Rifle", "EQUIPAMENTO", 522f, 214f, 180f, 40f, () => alternate = !alternate, ButtonBgAlt);
            MakeButton(retakesPage.transform, "Kit", "KIT", 716f, 214f, 120f, 40f, () => kit = !kit, ButtonBgAlt);
            MakeButton(retakesPage.transform, "Solo", "JOGAR CLUTCH SOLO", 850f, 214f, 198f, 40f, () =>
            {
                RetakeSettings s = owner.Game.CurrentRetakeSettings;
                s.alliedBot = false;
                s.site = siteB ? "B" : "A";
                s.enemyCount = count;
                s.formation = formation;
                s.alternateRifle = alternate;
                s.hasKit = kit;
                owner.Game.SetRetakeSettings(s);
                owner.RetryRetake();
            }, ButtonBg);

            MakeLabel(retakesPage.transform, "RetakeFooter", "F7 troca dificuldade. F8/F10 repetem rapidamente. O placar da sessão aparece no aviso.", 14, FontStyle.Normal, 20f, 268f, 1028f, 24f, TextMuted);
        }

        private void BuildSprayPage()
        {
            sprayPage = MakePanel(modal.transform, "SprayPage", 26f, 228f, 1068f, 306f, CardBg);
            MakeSection(sprayPage.transform, "Controle de spray", "Compare duas séries de 10 disparos da mesma arma de projétil único. O desvio é medido em relação ao primeiro disparo.");
            MakeButton(sprayPage.transform, "StartSpray", "INICIAR / FECHAR", 20f, 110f, 320f, 46f, owner.StartSprayAttempt, new Color(0.24f, 0.40f, 0.30f, 1f));
            sprayProgress = MakeLabel(sprayPage.transform, "Progress", string.Empty, 17, FontStyle.Bold, 360f, 118f, 688f, 34f, Good);
            sprayComparison = MakeLabel(sprayPage.transform, "Comparison", string.Empty, 17, FontStyle.Normal, 20f, 178f, 1028f, 96f, TextMain);
            MakeLabel(sprayPage.transform, "SprayHint", "A sobreposição de spray no HUD mostra o padrão da arma durante o treino.", 14, FontStyle.Normal, 20f, 280f, 1028f, 20f, TextMuted);
        }

        private int Difficulty()
        {
            return owner.Game.ClassicPractice != null ? owner.Game.ClassicPractice.Difficulty : 1;
        }

        public void Show(bool visible, bool open)
        {
            bool allowed = visible && owner != null && owner.Game != null && owner.Game.IsOfflinePractice;
            if (canvas != null)
                canvas.enabled = allowed;
            if (ownedEventSystem != null)
            {
                ownedEventSystem.SetActive(allowed && (EventSystem.current == null || EventSystem.current.gameObject == ownedEventSystem));
            }
            if (launcher != null)
                launcher.SetActive(allowed && !open);
            if (live != null)
                live.gameObject.SetActive(allowed && !open);
            if (modal != null)
                modal.SetActive(allowed && open);

            if (allowed && open && !wasOpen && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(closeSelection);
            else if ((!allowed || !open) && wasOpen && EventSystem.current != null &&
                EventSystem.current.currentSelectedGameObject != null &&
                EventSystem.current.currentSelectedGameObject.transform.IsChildOf(transform))
                EventSystem.current.SetSelectedGameObject(null);

            wasOpen = allowed && open;
        }

        public void Refresh(string message, bool dead)
        {
            if (owner == null || owner.Game == null || !owner.Game.IsOfflinePractice || Time.unscaledTime < nextRefresh)
                return;

            nextRefresh = Time.unscaledTime + 0.12f;
            Rect safe = Screen.safeArea;
            PracticeViewport layout = PracticeViewport.Fit(Screen.width, Screen.height, safe.x, safe.y, safe.width, safe.height, canvas.scaleFactor);

            RectTransform modalRect = (RectTransform)modal.transform;
            modalRect.anchoredPosition = new Vector2(layout.CenterX, layout.CenterY);
            modalRect.localScale = Vector3.one * layout.ModalScale;
            ((RectTransform)launcher.transform).anchoredPosition = new Vector2(-22f - layout.Right, -146f - layout.Top);
            live.rectTransform.anchoredPosition = new Vector2(-22f - layout.Right, -198f - layout.Top);

            map.text = "MAPA  •  " + (owner.Game.ActiveMap != null ? owner.Game.ActiveMap.displayName : "indisponível");
            notice.text = string.IsNullOrEmpty(message) ? "Escolha um modo de treino e use os botões para começar." : message;
            modeHint.text = owner.Workspace.ToString().ToUpperInvariant();

            clutch.text = $"Clutch  1 x {count}    •    Site {(siteB ? "B" : "A")}    •    Formação {formation + 1}    •    {(alternate ? "AK-47" : "M4A4")}    •    {(kit ? "Com kit" : "Sem kit")}";

            classicPage.SetActive(owner.Workspace == PracticeTrainingWorkspace.Classic);
            utilityPage.SetActive(owner.Workspace == PracticeTrainingWorkspace.Utilities);
            movementPage.SetActive(owner.Workspace == PracticeTrainingWorkspace.Movement);
            retakesPage.SetActive(owner.Workspace == PracticeTrainingWorkspace.Retakes);
            sprayPage.SetActive(owner.Workspace == PracticeTrainingWorkspace.Spray);

            if (mirageRoute != null)
                mirageRoute.interactable = owner.ActionsAllowed && owner.Game.ActiveMap != null && owner.Game.ActiveMap.mapId == "mirage";

            if (owner.Workspace == PracticeTrainingWorkspace.Spray)
            {
                sprayProgress.text = PracticeSprayObserver.Live;
                sprayComparison.text = string.IsNullOrEmpty(PracticeSprayObserver.Summary)
                    ? "Nenhuma série registrada ainda. Inicie, atire 10 disparos e repita para comparar."
                    : PracticeSprayObserver.Summary;
            }

            if (owner.Workspace == PracticeTrainingWorkspace.Movement)
                movementComparison.text = string.IsNullOrEmpty(owner.Movement.Comparison) ? "Sem comparação anterior ainda." : owner.Movement.Comparison;

            if (owner.Workspace == PracticeTrainingWorkspace.Utilities)
                utilityComparison.text = string.IsNullOrEmpty(owner.Utilities.Comparison) ? "Sem comparação anterior ainda." : owner.Utilities.Comparison;

            kind.text = "TIPO: " + owner.Utilities.SelectedType;
            strength.text = "FORÇA: " + new[] { "CURTA", "MÉDIA", "LONGA" }[Mathf.Clamp(owner.Utilities.Intensity, 0, 2)];
            utilityStatus.text = owner.Utilities.Status;
            saved.text = $"Salvos: {owner.Utilities.SavedCount}/24  •  Selecionado: {owner.Utilities.SavedLabel}";
            saveButton.interactable = owner.ActionsAllowed && owner.Utilities.HasCompletedThrow;

            string drillName = owner.Movement.Drill == MovementTrainingDrill.CounterStrafe ? "COUNTER-STRAFE" :
                owner.Movement.Drill == MovementTrainingDrill.CornerEntry ? "ENTRADA DE CANTO" : "VELOCIDADE / PERCURSO";
            drill.text = "EXERCÍCIO: " + drillName;
            points.text = $"Início: {(owner.Movement.HasStart ? "pronto" : "faltando")}  •  Quina: {(owner.Movement.HasCorner ? "pronto" : "faltando")}  •  Chegada: {(owner.Movement.HasFinish ? "pronto" : "faltando")}";

            movementStatus.text = owner.Movement.Status + $"\nTempo: {owner.Movement.Metrics.Elapsed:F2}s  •  Distância: {owner.Movement.Metrics.Distance:F2} m  •  Pico: {owner.Movement.Metrics.PeakSpeed:F2} m/s";

            if (dead)
            {
                live.text = "TREINO\nVocê morreu.\nUse F8 ou REINICIAR para voltar.";
            }
            else if (owner.Workspace == PracticeTrainingWorkspace.Spray)
            {
                live.text = "SPRAY\n" + PracticeSprayObserver.Live;
            }
            else if (owner.Workspace == PracticeTrainingWorkspace.Utilities)
            {
                live.text = "UTILITÁRIOS\n" + owner.Utilities.Status;
            }
            else if (owner.Workspace == PracticeTrainingWorkspace.Movement)
            {
                live.text = drillName + "\n" + owner.Movement.Status;
            }
            else
            {
                live.text = "PRÁTICA OFFLINE\nF6 modo  •  F7 dificuldade\nF8 reiniciar  •  F9 painel";
            }
        }

        private void MakeSection(Transform parent, string title, string description)
        {
            MakeLabel(parent, "SectionTitle", title.ToUpperInvariant(), 18, FontStyle.Bold, 20f, 14f, 700f, 28f, Accent);
            MakeLabel(parent, "SectionDesc", description, 15, FontStyle.Normal, 20f, 42f, 1028f, 28f, TextMuted);
        }

        private GameObject MakePanel(Transform parent, string name, float x, float y, float width, float height, Color color)
        {
            var node = new GameObject(name, typeof(RectTransform), typeof(Image));
            node.transform.SetParent(parent, false);
            RectTransform rect = (RectTransform)node.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
            node.GetComponent<Image>().color = color;
            return node;
        }

        private static void AddOutline(GameObject node, Color color)
        {
            Outline outline = node.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(1f, -1f);
        }

        private Text MakeText(Transform parent, string name, string text, int size, FontStyle style, TextAnchor anchor, Color color)
        {
            var node = new GameObject(name, typeof(RectTransform), typeof(Text));
            node.transform.SetParent(parent, false);
            Text label = node.GetComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.fontStyle = style;
            label.text = text;
            label.color = color;
            label.alignment = anchor;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.supportRichText = false;
            label.raycastTarget = false;
            return label;
        }

        private Text MakeLabel(Transform parent, string name, string text, int size, FontStyle style, float x, float y, float width, float height, Color color)
        {
            var node = new GameObject(name, typeof(RectTransform), typeof(Text));
            node.transform.SetParent(parent, false);
            RectTransform rect = (RectTransform)node.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);

            Text label = node.GetComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.fontStyle = style;
            label.text = text;
            label.color = color;
            label.alignment = TextAnchor.UpperLeft;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.supportRichText = false;
            label.raycastTarget = false;
            return label;
        }

        private Button MakeButton(Transform parent, string name, string text, float x, float y, float width, float height, Action action, Color color)
        {
            GameObject node = MakePanel(parent, name, x, y, width, height, color);
            Button button = node.AddComponent<Button>();
            button.targetGraphic = node.GetComponent<Image>();
            button.onClick.AddListener(() =>
            {
                if (owner != null && owner.ActionsAllowed)
                    action();
            });

            Text label = MakeLabel(node.transform, "Label", text, 14, FontStyle.Bold, 8f, 4f, width - 16f, height - 8f, TextMain);
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            return button;
        }

        private static void StyleButtonLabel(Button button, int size, FontStyle style)
        {
            if (button == null)
                return;
            Text label = button.GetComponentInChildren<Text>();
            if (label == null)
                return;
            label.fontSize = size;
            label.fontStyle = style;
        }

        private InputField MakeInput(Transform parent, string name, float x, float y, float width, float height, string placeholder)
        {
            GameObject node = MakePanel(parent, name, x, y, width, height, new Color(0.04f, 0.07f, 0.10f, 1f));
            AddOutline(node, new Color(0.30f, 0.45f, 0.58f, 0.7f));

            InputField field = node.AddComponent<InputField>();
            Text text = MakeLabel(node.transform, "Text", string.Empty, 15, FontStyle.Normal, 10f, 6f, width - 20f, height - 12f, TextMain);
            text.alignment = TextAnchor.MiddleLeft;
            text.verticalOverflow = VerticalWrapMode.Overflow;

            Text placeholderLabel = MakeLabel(node.transform, "Placeholder", placeholder, 14, FontStyle.Italic, 10f, 6f, width - 20f, height - 12f, new Color(0.62f, 0.70f, 0.78f, 0.75f));
            placeholderLabel.alignment = TextAnchor.MiddleLeft;

            field.textComponent = text;
            field.placeholder = placeholderLabel;
            field.characterLimit = 48;
            field.lineType = InputField.LineType.SingleLine;
            field.targetGraphic = node.GetComponent<Image>();
            return field;
        }
    }
}


