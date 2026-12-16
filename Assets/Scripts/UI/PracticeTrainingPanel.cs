using System;
using CS2Prototype.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CS2Prototype.UI
{
    /// <summary>Own canvas only; does not edit, reparent or serialize the scene's HUD/menu.</summary>
    public sealed class PracticeTrainingPanel : MonoBehaviour
    {
        private PracticeTrainingController owner;
        private Canvas canvas;
        private GameObject launcher, modal, classicPage, utilityPage, movementPage, retakesPage;
        private Font font;
        private UnityEngine.UI.Text map, notice, live, utilityStatus, saved, kind, strength, movementStatus, drill, points;
        private UnityEngine.UI.InputField saveName;
        private UnityEngine.UI.Button saveButton;
        private GameObject closeSelection;
        private GameObject ownedEventSystem;
        private UnityEngine.UI.Text clutch, movementComparison, utilityComparison, sprayProgress, sprayComparison;
        private GameObject sprayPage;
        private UnityEngine.UI.Button mirageRoute;
        private int count = 2, formation;
        private bool siteB, alternate, kit = true;
        private bool wasOpen;
        private float nextRefresh;

        public void Bind(PracticeTrainingController controller)
        {
            owner = controller;
            if (canvas != null) return;
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 75;
            var scaler = gameObject.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = .5f;
            gameObject.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            if (EventSystem.current == null && FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include) == null)
            {
                ownedEventSystem = new GameObject("Practice / input events", typeof(EventSystem), typeof(StandaloneInputModule));
                ownedEventSystem.transform.SetParent(transform, false);
            }
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var launchButton = Button(transform, "PracticeTools", "TREINOS  [F9]", 0, 0, 210, 44, () => owner.SetPanelOpen(true));
            launcher = launchButton.gameObject;
            var launchRect = (RectTransform)launcher.transform;
            launchRect.anchorMin = launchRect.anchorMax = launchRect.pivot = new Vector2(1, 1);
            launchRect.anchoredPosition = new Vector2(-22, -146);
            live = Label(transform, "PracticeLive", "", 15, 0, 0, 410, 92);
            var liveRect = live.rectTransform;
            liveRect.anchorMin = liveRect.anchorMax = liveRect.pivot = new Vector2(1, 1);
            liveRect.anchoredPosition = new Vector2(-22, -196);
            live.alignment = TextAnchor.UpperRight;

            modal = Panel(transform, "PracticeModal", 0, 0, 1120, 654, new Color(.035f, .05f, .073f, .985f));
            var rect = (RectTransform)modal.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = Vector2.zero;
            Label(modal.transform, "Title", "PRÁTICA OFFLINE", 25, 26, 17, 700, 38);
            closeSelection = Button(modal.transform, "Close", "VOLTAR AO MUNDO  [F9]", 810, 18, 284, 38, () => owner.SetPanelOpen(false)).gameObject;
            Label(modal.transform, "Safety", "Só treino: sem rede, MMR, bots extras ou alteração de física/armas. F8 = reinício rápido.", 15, 26, 60, 1068, 27);
            Button(modal.transform, "PreviousMap", "< MAPA", 26, 96, 128, 36, () => owner.CycleMap(-1));
            map = Label(modal.transform, "Map", "", 20, 166, 96, 690, 36);
            Button(modal.transform, "NextMap", "MAPA >", 966, 96, 128, 36, () => owner.CycleMap(1));
            Button(modal.transform, "Classic", "DESAFIOS ORIGINAIS", 26, 148, 202, 40, () => owner.ChooseWorkspace(PracticeTrainingWorkspace.Classic));
            Button(modal.transform, "Utilities", "UTILITÁRIOS", 242, 148, 202, 40, () => owner.ChooseWorkspace(PracticeTrainingWorkspace.Utilities));
            Button(modal.transform, "Movement", "MOVIMENTO", 458, 148, 202, 40, () => owner.ChooseWorkspace(PracticeTrainingWorkspace.Movement));
            Button(modal.transform, "Retakes", "RETAKE / CLUTCH", 674, 148, 202, 40, () => owner.ChooseWorkspace(PracticeTrainingWorkspace.Retakes));
            Button(modal.transform, "Spray", "SPRAY", 890, 148, 204, 40, () => owner.ChooseWorkspace(PracticeTrainingWorkspace.Spray));

            classicPage = Panel(modal.transform, "ClassicPage", 26, 206, 1068, 316, new Color(.075f, .1f, .14f));
            Label(classicPage.transform, "Help", "Desafios originais e torre com escada no mapa ARENA DE TREINO.\nF6 troca desafio; F7 troca dificuldade; F8 recupera o jogador e reinicia.\nA média exibida é tempo observado até acertar o alvo, não latência de hardware.", 19, 20, 16, 1028, 100);
            Button(classicPage.transform, "Reflex", "REFLEXO · 30 s", 20, 146, 324, 44, () => owner.StartClassic(TrainingChallengeType.Reflex30s, Difficulty()));
            Button(classicPage.transform, "Precision", "PRECISÃO · 30 s", 372, 146, 324, 44, () => owner.StartClassic(TrainingChallengeType.PrecisionSmall, Difficulty()));
            Button(classicPage.transform, "Course", "CIRCUITO ORIGINAL", 724, 146, 324, 44, () => owner.StartClassic(TrainingChallengeType.MovementCourse, Difficulty()));
            Button(classicPage.transform, "Difficulty", "ALTERAR DIFICULDADE", 20, 216, 324, 44, () =>
            {
                var arena = owner.Game.ClassicPractice;
                owner.StartClassic(arena != null ? arena.ActiveChallenge : TrainingChallengeType.Reflex30s, (Difficulty() + 1) % 3);
            });

            utilityPage = Panel(modal.transform, "UtilityPage", 26, 206, 1068, 316, new Color(.075f, .1f, .14f));
            Label(utilityPage.transform, "Help", "1. Mire no mundo e marque um alvo.  2. Lance de uma posição apoiada.\n3. Após a detonação, salve e repita. Azul = observado; dourado = gravação anterior.\nObjetivo: detonar a até 2,5 m do ponto. Não é uma medida de cobertura, dano ou cegueira.", 16, 18, 10, 1030, 72);
            var typeButton = Button(utilityPage.transform, "Type", "", 18, 92, 240, 36, () => owner.Utilities.CycleType());
            kind = typeButton.GetComponentInChildren<UnityEngine.UI.Text>();
            var intensityButton = Button(utilityPage.transform, "Intensity", "", 274, 92, 240, 36, () => owner.Utilities.CycleIntensity());
            strength = intensityButton.GetComponentInChildren<UnityEngine.UI.Text>();
            Button(utilityPage.transform, "MarkTarget", "MARCAR ALVO / FECHAR", 530, 92, 250, 36, () => owner.RunInWorld(() => owner.Utilities.MarkTarget()));
            Button(utilityPage.transform, "Throw", "LANÇAR / FECHAR", 796, 92, 254, 36, () => owner.RunInWorld(() => owner.Utilities.ThrowSelected()));
            saveName = Input(utilityPage.transform, "SaveName", 18, 144, 284, 36);
            saveButton = Button(utilityPage.transform, "Save", "SALVAR ÚLTIMO", 316, 144, 230, 36, () => owner.Utilities.SaveLast(saveName.text));
            Button(utilityPage.transform, "SelectSaved", "PRÓXIMO SALVO", 560, 144, 230, 36, () => owner.Utilities.NextSaved());
            Button(utilityPage.transform, "DeleteSaved", "REMOVER SALVO", 804, 144, 246, 36, () => owner.Utilities.DeleteSelected());
            saved = Label(utilityPage.transform, "Selected", "", 16, 18, 188, 750, 28);
            Button(utilityPage.transform, "Replay", "REPETIR REAL / FECHAR", 796, 190, 254, 36, () => owner.RunInWorld(() => owner.Utilities.ReplaySelected()));
            utilityStatus = Label(utilityPage.transform, "Result", "", 16, 18, 224, 1030, 42);
            utilityComparison = Label(utilityPage.transform, "Comparison", "", 14, 18, 267, 1030, 45);

            movementPage = Panel(modal.transform, "MovementPage", 26, 206, 1068, 316, new Color(.075f, .1f, .14f));
            Label(movementPage.transform, "Help", "Monte um percurso no próprio mapa: marque o INÍCIO aqui, caminhe e marque QUINA e CHEGADA.\nCounter-strafe usa só o início; canto exige os três pontos (visão para a saída ≤ 20° e freada na chegada).\nVelocidade usa início/chegada. Métricas reais de movimento; abrir menus cancela a tentativa, sem resultado.", 16, 18, 10, 1030, 78);
            var drillButton = Button(movementPage.transform, "Drill", "", 18, 102, 356, 40, () => owner.Movement.CycleDrill());
            drill = drillButton.GetComponentInChildren<UnityEngine.UI.Text>();
            Button(movementPage.transform, "StartMarker", "INÍCIO AQUI", 390, 102, 210, 40, () => owner.Movement.Mark(0));
            Button(movementPage.transform, "CornerMarker", "QUINA AQUI", 616, 102, 210, 40, () => owner.Movement.Mark(1));
            Button(movementPage.transform, "EndMarker", "CHEGADA AQUI", 842, 102, 208, 40, () => owner.Movement.Mark(2));
            points = Label(movementPage.transform, "Markers", "", 16, 18, 153, 400, 28);
            mirageRoute = Button(movementPage.transform, "MirageBApps", "B APPS · MIRAGE", 430, 155, 278, 44, () => owner.Movement.LoadMirageApartmentsRoute());
            Button(movementPage.transform, "BeginAttempt", "INICIAR / FECHAR", 738, 155, 312, 44, () => owner.StartMovementAttempt());
            movementStatus = Label(movementPage.transform, "Metrics", "", 17, 18, 213, 1030, 50);
            movementComparison = Label(movementPage.transform, "Comparison", "", 14, 18, 267, 1030, 45);

            sprayPage = Panel(modal.transform, "SprayPage", 26, 206, 1068, 316, new Color(.075f, .1f, .14f));
            Label(sprayPage.transform, "Help", "Compare duas séries de 10 disparos da mesma arma de projétil único. O desvio é medido em relação ao primeiro disparo, não ao alvo.", 18, 18, 15, 1030, 70);
            Button(sprayPage.transform, "StartSpray", "INICIAR / FECHAR", 18, 100, 340, 44, owner.StartSprayAttempt);
            sprayProgress = Label(sprayPage.transform, "Progress", "", 16, 380, 101, 666, 40);
            sprayComparison = Label(sprayPage.transform, "Comparison", "", 18, 18, 170, 1030, 90);

            retakesPage = Panel(modal.transform, "RetakesPage", 26, 206, 1068, 316, new Color(.075f, .1f, .14f));
            Label(retakesPage.transform, "Help", "Retake pós-plant: você + aliado CT contra os T escondidos no bombsite, C4 plantada.\nDesarme com E (ou X). F7 troca a dificuldade; F8/F10 repetem na hora. Placar da sessão no aviso.", 16, 18, 10, 1030, 72);
            Button(retakesPage.transform, "StartRetake", "INICIAR RETAKE / FECHAR", 18, 102, 340, 44, () => {
                owner.Game.SetRetakeSettings(RetakeSettings.ForDifficulty(owner.Game.CurrentRetakeSettings.difficulty));
                owner.RetryRetake();
            });
            Button(retakesPage.transform, "CycleDifficulty", "ALTERAR DIFICULDADE", 372, 102, 340, 44, () => owner.CycleRetakeDifficulty());
            Button(retakesPage.transform, "StopRetake", "ENCERRAR RETAKE", 726, 102, 324, 44, () => owner.StopRetakes());

            clutch = Label(retakesPage.transform, "Clutch", "", 18, 18, 158, 1030, 38);
            Button(retakesPage.transform, "Count", "INIMIGOS", 18, 206, 180, 40, () => count = count % 5 + 1);
            Button(retakesPage.transform, "Site", "SITE", 210, 206, 120, 40, () => siteB = !siteB);
            Button(retakesPage.transform, "Posts", "POSIÇÕES", 342, 206, 180, 40, () => formation = (formation + 1) % 4);
            Button(retakesPage.transform, "Rifle", "EQUIPAMENTO", 534, 206, 210, 40, () => alternate = !alternate);
            Button(retakesPage.transform, "Kit", "KIT", 756, 206, 130, 40, () => kit = !kit);
            Button(retakesPage.transform, "Solo", "JOGAR CLUTCH SOLO", 18, 258, 340, 44, () => {
                var s = owner.Game.CurrentRetakeSettings;
                s.alliedBot = false;
                s.site = siteB ? "B" : "A";
                s.enemyCount = count;
                s.formation = formation;
                s.alternateRifle = alternate;
                s.hasKit = kit;
                owner.Game.SetRetakeSettings(s);
                owner.RetryRetake();
            });

            notice = Label(modal.transform, "Notice", "", 16, 26, 538, 790, 84);
            Button(modal.transform, "Restart", "REINICIAR / RECUPERAR", 836, 551, 258, 48, () => owner.RunInWorld(owner.Restart));
            Show(false, false);
        }

        private int Difficulty() => owner.Game.ClassicPractice != null ? owner.Game.ClassicPractice.Difficulty : 1;

        public void Show(bool visible, bool open)
        {
            bool allowed = visible && owner != null && owner.Game != null && owner.Game.IsOfflinePractice;
            if (canvas != null) canvas.enabled = allowed;
            if (ownedEventSystem != null) ownedEventSystem.SetActive(allowed &&
                (EventSystem.current == null || EventSystem.current.gameObject == ownedEventSystem));
            if (launcher != null) launcher.SetActive(allowed && !open);
            if (live != null) live.gameObject.SetActive(allowed && !open);
            if (modal != null) modal.SetActive(allowed && open);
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
            if (owner == null || owner.Game == null || !owner.Game.IsOfflinePractice || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + .12f;
            Rect safe = Screen.safeArea;
            var layout = PracticeViewport.Fit(Screen.width, Screen.height, safe.x, safe.y,
                safe.width, safe.height, canvas.scaleFactor);
            var modalRect = (RectTransform)modal.transform;
            modalRect.anchoredPosition = new Vector2(layout.CenterX, layout.CenterY);
            modalRect.localScale = Vector3.one * layout.ModalScale;
            ((RectTransform)launcher.transform).anchoredPosition = new Vector2(-22 - layout.Right, -146 - layout.Top);
            live.rectTransform.anchoredPosition = new Vector2(-22 - layout.Right, -196 - layout.Top);
            map.text = "MAPA · " + (owner.Game.ActiveMap != null ? owner.Game.ActiveMap.displayName : "indisponível");
            notice.text = message;
            clutch.text = $"CLUTCH  1 × {count}    ·    Site {(siteB ? "B" : "A")}    ·    Formação {formation + 1}    ·    {(alternate ? "AK-47" : "M4A4")}    ·    {(kit ? "Com kit" : "Sem kit")}";
            classicPage.SetActive(owner.Workspace == PracticeTrainingWorkspace.Classic);
            utilityPage.SetActive(owner.Workspace == PracticeTrainingWorkspace.Utilities);
            movementPage.SetActive(owner.Workspace == PracticeTrainingWorkspace.Movement);
            mirageRoute.interactable = owner.ActionsAllowed && owner.Game.ActiveMap?.mapId == "mirage";
            if (retakesPage != null) retakesPage.SetActive(owner.Workspace == PracticeTrainingWorkspace.Retakes);
            sprayPage.SetActive(owner.Workspace == PracticeTrainingWorkspace.Spray);
            if (owner.Workspace == PracticeTrainingWorkspace.Spray)
            {
                sprayProgress.text = PracticeSprayObserver.Live;
                sprayComparison.text = PracticeSprayObserver.Summary;
            }
            if (owner.Workspace == PracticeTrainingWorkspace.Movement) movementComparison.text = owner.Movement.Comparison;
            if (owner.Workspace == PracticeTrainingWorkspace.Utilities) utilityComparison.text = owner.Utilities.Comparison;
            var u = owner.Utilities;
            kind.text = "TIPO: " + u.SelectedType;
            strength.text = "FORÇA: " + new[] { "CURTA", "MÉDIA", "LONGA" }[u.Intensity];
            utilityStatus.text = u.Status;
            saved.text = $"SALVOS {u.SavedCount}/24 · {u.SavedLabel}";
            saveButton.interactable = owner.ActionsAllowed && u.HasCompletedThrow;
            var m = owner.Movement;
            string drillName = m.Drill == MovementTrainingDrill.CounterStrafe ? "COUNTER-STRAFE" :
                m.Drill == MovementTrainingDrill.CornerEntry ? "ENTRADA DE CANTO" : "VELOCIDADE / PERCURSO";
            drill.text = "EXERCÍCIO: " + drillName;
            points.text = $"INÍCIO: {(m.HasStart ? "SIM" : "NÃO")} · QUINA: {(m.HasCorner ? "SIM" : "NÃO")} · CHEGADA: {(m.HasFinish ? "SIM" : "NÃO")}";
            var metrics = m.Metrics;
            movementStatus.text = m.Status + $"\n{metrics.Elapsed:F2}s · {metrics.Distance:F2} m · pico {metrics.PeakSpeed:F2} m/s";
            live.text = dead ? "TREINO · VOCÊ MORREU\nF8 / REINICIAR para recuperar" :
                owner.Workspace == PracticeTrainingWorkspace.Spray ? "SPRAY · " + PracticeSprayObserver.Live :
                owner.Workspace == PracticeTrainingWorkspace.Utilities ? "UTILITÁRIOS · " + u.Status :
                owner.Workspace == PracticeTrainingWorkspace.Movement ? drillName + "\n" + m.Status :
                "PRÁTICA OFFLINE\nF6 modo · F7 dificuldade · F8 reiniciar\nF9 controles / mapas / dois treinos";
        }

        private GameObject Panel(Transform parent, string name, float x, float y, float width, float height, Color color)
        {
            var node = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image));
            Place(node, parent, x, y, width, height);
            node.GetComponent<UnityEngine.UI.Image>().color = color;
            return node;
        }

        private UnityEngine.UI.Text Label(Transform parent, string name, string text, int size, float x, float y, float width, float height)
        {
            var node = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Text));
            Place(node, parent, x, y, width, height);
            var label = node.GetComponent<UnityEngine.UI.Text>();
            label.font = font; label.fontSize = size; label.text = text;
            label.color = new Color(.9f, .94f, 1f); label.raycastTarget = false; label.supportRichText = false;
            label.alignment = TextAnchor.UpperLeft;
            return label;
        }

        private UnityEngine.UI.Button Button(Transform parent, string name, string text, float x, float y, float width, float height, Action action)
        {
            var node = Panel(parent, name, x, y, width, height, new Color(.16f, .24f, .32f));
            var button = node.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic = node.GetComponent<UnityEngine.UI.Image>();
            button.onClick.AddListener(() => { if (owner != null && owner.ActionsAllowed) action(); });
            var label = Label(node.transform, "Label", text, 15, 5, 2, width - 10, height - 4);
            label.alignment = TextAnchor.MiddleCenter;
            return button;
        }

        private UnityEngine.UI.InputField Input(Transform parent, string name, float x, float y, float width, float height)
        {
            var node = Panel(parent, name, x, y, width, height, new Color(.035f, .055f, .08f));
            var field = node.AddComponent<UnityEngine.UI.InputField>();
            field.textComponent = Label(node.transform, "Text", "", 16, 8, 2, width - 16, height - 4);
            field.textComponent.alignment = TextAnchor.MiddleLeft;
            field.placeholder = Label(node.transform, "Placeholder", "Nome do lançamento (opcional)", 14, 8, 2, width - 16, height - 4);
            field.characterLimit = 48;
            field.lineType = UnityEngine.UI.InputField.LineType.SingleLine;
            field.targetGraphic = node.GetComponent<UnityEngine.UI.Image>();
            return field;
        }

        private static void Place(GameObject node, Transform parent, float x, float y, float width, float height)
        {
            node.transform.SetParent(parent, false);
            var rect = (RectTransform)node.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }
    }
}
