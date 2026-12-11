#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using CS2Prototype.Network.UGS.Matchmaking;
using CS2Prototype.UI.UGS;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace CS2Prototype.Editor.UGS
{
    /// <summary>
    /// Builds uGUI prefabs for UGS lobby flows: room list, create room, join room, and matchmaking.
    /// </summary>
    public static class UgsLobbyUiBuilder
    {
        private const string MenuRoot = "CS2 Prototype/UGS/UI/";
        private const string PrefabRoot = "Assets/Prefabs/UI/UGS";

        private static readonly Color PanelColor = new Color(0.12f, 0.14f, 0.18f, 0.96f);
        private static readonly Color HeaderColor = new Color(0.95f, 0.95f, 0.95f, 1f);
        private static readonly Color LabelColor = new Color(0.82f, 0.86f, 0.92f, 1f);
        private static readonly Color SubtleTextColor = new Color(0.70f, 0.75f, 0.82f, 1f);
        private static readonly Color InputBgColor = new Color(0.18f, 0.20f, 0.25f, 1f);
        private static readonly Color ButtonColor = new Color(0.23f, 0.42f, 0.72f, 1f);
        private static readonly Color SecondaryButtonColor = new Color(0.28f, 0.30f, 0.35f, 1f);
        private static readonly Color RowColor = new Color(0.17f, 0.19f, 0.24f, 0.95f);

        private static Font _builtinFont;

        [MenuItem(MenuRoot + "Build All Lobby UI Prefabs")]
        public static void BuildAll()
        {
            EnsureFolders();

            var created = new List<string>
            {
                BuildAuthPanelPrefab(),
                BuildLobbyRoomListPrefab(),
                BuildCreateRoomPanelPrefab(),
                BuildJoinRoomPanelPrefab(),
                BuildPartyLobbyPanelPrefab(),
                BuildMatchmakingPanelPrefab(),
                BuildMatchFoundPanelPrefab()
            };

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string message = "Built UGS lobby UI prefabs:\n" + string.Join("\n", created);
            Debug.Log("[UgsLobbyUiBuilder] " + message);
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("UGS Lobby UI Builder", message, "OK");
        }

        [MenuItem(MenuRoot + "Build Lobby Room List Prefab")]
        public static void BuildLobbyRoomListOnly()
        {
            EnsureFolders();
            string path = BuildLobbyRoomListPrefab();
            SaveAndNotify(new[] { path });
        }

        [MenuItem(MenuRoot + "Build Create Room Panel Prefab")]
        public static void BuildCreateRoomOnly()
        {
            EnsureFolders();
            string path = BuildCreateRoomPanelPrefab();
            SaveAndNotify(new[] { path });
        }

        [MenuItem(MenuRoot + "Build Join Room Panel Prefab")]
        public static void BuildJoinRoomOnly()
        {
            EnsureFolders();
            string path = BuildJoinRoomPanelPrefab();
            SaveAndNotify(new[] { path });
        }

        [MenuItem(MenuRoot + "Build Matchmaking Panel Prefab")]
        public static void BuildMatchmakingOnly()
        {
            EnsureFolders();
            string path = BuildMatchmakingPanelPrefab();
            SaveAndNotify(new[] { path });
        }

        private static void SaveAndNotify(IEnumerable<string> paths)
        {
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            string message = "Built prefabs:\n" + string.Join("\n", paths);
            Debug.Log("[UgsLobbyUiBuilder] " + message);
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("UGS Lobby UI Builder", message, "OK");
        }

        private static string BuildLobbyRoomListPrefab()
        {
            GameObject root = CreatePanelRoot("LobbyRoomListPanel", new Vector2(860f, 560f));
            try
            {
                CreateHeader(root.transform, "Lobby Room List");

                GameObject scrollGo = CreateScrollView(root.transform, "RoomScrollView", new Vector2(0f, -40f), new Vector2(0f, -90f));
                RectTransform content = scrollGo.transform.Find("Viewport/Content") as RectTransform;

                GameObject emptyState = CreateTextObject("EmptyState", root.transform, "No rooms found.", 18, SubtleTextColor, TextAnchor.MiddleCenter);
                Stretch(emptyState.GetComponent<RectTransform>(), new Vector2(40f, 120f), new Vector2(-40f, -120f));

                GameObject rowTemplateGo = CreateRoomRowTemplate(content);
                rowTemplateGo.SetActive(false);

                LobbyRoomListPresenter presenter = root.AddComponent<LobbyRoomListPresenter>();
                SerializedObject so = new SerializedObject(presenter);
                so.FindProperty("contentRoot").objectReferenceValue = content;
                so.FindProperty("rowTemplate").objectReferenceValue = rowTemplateGo.GetComponent<LobbyRoomListRowView>();
                so.FindProperty("emptyStateRoot").objectReferenceValue = emptyState;
                so.FindProperty("emptyStateLabel").objectReferenceValue = emptyState.GetComponent<Text>();
                so.FindProperty("emptyStateMessage").stringValue = "No rooms found.";
                so.FindProperty("clearOnDisable").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, "LobbyRoomListPanel.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject CreateRoomRowTemplate(Transform parent)
        {
            GameObject row = CreateUiObject("RoomRowTemplate", parent, typeof(Image), typeof(LayoutElement), typeof(HorizontalLayoutGroup), typeof(Button), typeof(LobbyRoomListRowView));
            Image bg = row.GetComponent<Image>();
            bg.color = RowColor;

            LayoutElement le = row.GetComponent<LayoutElement>();
            le.preferredHeight = 56f;
            le.flexibleWidth = 1f;

            HorizontalLayoutGroup layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 8, 8);
            layout.spacing = 10f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            Button button = row.GetComponent<Button>();
            button.targetGraphic = bg;

            Text roomName = CreateRowText(row.transform, "RoomNameText", "Room Name", 18, HeaderColor, 220f);
            Text mode = CreateRowText(row.transform, "ModeText", "Mode", 16, LabelColor, 110f);
            Text map = CreateRowText(row.transform, "MapText", "Map", 16, LabelColor, 120f);
            Text players = CreateRowText(row.transform, "PlayersText", "0/0", 16, LabelColor, 80f);
            Text ping = CreateRowText(row.transform, "PingRegionText", "Region | -- ms", 16, SubtleTextColor, 160f);

            GameObject lockRoot = CreateUiObject("LockState", row.transform, typeof(LayoutElement));
            LayoutElement lockLe = lockRoot.GetComponent<LayoutElement>();
            lockLe.preferredWidth = 90f;
            lockLe.preferredHeight = 32f;
            lockLe.flexibleWidth = 0f;

            Image lockImage = lockRoot.AddComponent<Image>();
            lockImage.color = new Color(0.85f, 0.35f, 0.35f, 0.9f);
            lockImage.enabled = false;

            GameObject lockLabelGo = CreateTextObject("LockLabel", lockRoot.transform, "PRIVATE", 14, HeaderColor, TextAnchor.MiddleCenter);
            Stretch(lockLabelGo.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);
            Text lockLabel = lockLabelGo.GetComponent<Text>();
            lockLabel.gameObject.SetActive(false);

            LobbyRoomListRowView rowView = row.GetComponent<LobbyRoomListRowView>();
            SerializedObject so = new SerializedObject(rowView);
            so.FindProperty("roomNameText").objectReferenceValue = roomName;
            so.FindProperty("modeText").objectReferenceValue = mode;
            so.FindProperty("mapText").objectReferenceValue = map;
            so.FindProperty("playersText").objectReferenceValue = players;
            so.FindProperty("pingRegionText").objectReferenceValue = ping;
            so.FindProperty("lockIconRoot").objectReferenceValue = lockRoot;
            so.FindProperty("lockIconImage").objectReferenceValue = lockImage;
            so.FindProperty("lockStateText").objectReferenceValue = lockLabel;
            so.FindProperty("selectButton").objectReferenceValue = button;
            so.ApplyModifiedPropertiesWithoutUndo();

            return row;
        }

        private static string BuildCreateRoomPanelPrefab()
        {
            GameObject root = CreatePanelRoot("CreateRoomPanel", new Vector2(640f, 560f));
            try
            {
                CreateHeader(root.transform, "Create Room");

                float y = -80f;
                InputField roomName = CreateLabeledInput(root.transform, "RoomName", "Room Name", new Vector2(40f, y), new Vector2(-40f, y - 34f));
                y -= 72f;
                Dropdown map = CreateLabeledDropdown(root.transform, "Map", "Map", new Vector2(40f, y), new Vector2(-40f, y - 34f), new List<string> { "mirage", "vertigo", "cache", "training" });
                y -= 72f;
                Dropdown mode = CreateLabeledDropdown(root.transform, "Mode", "Mode", new Vector2(40f, y), new Vector2(-40f, y - 34f), new List<string> { "Competitive", "Casual", "Deathmatch" });
                y -= 72f;
                InputField maxPlayers = CreateLabeledInput(root.transform, "MaxPlayers", "Max Players", new Vector2(40f, y), new Vector2(-40f, y - 34f));
                maxPlayers.contentType = InputField.ContentType.IntegerNumber;
                maxPlayers.text = "10";
                y -= 72f;
                Toggle publicPrivate = CreateLabeledToggle(root.transform, "PublicPrivate", "Public Room", new Vector2(40f, y), new Vector2(-40f, y - 30f), true);
                y -= 64f;
                InputField password = CreateLabeledInput(root.transform, "Password", "Password", new Vector2(40f, y), new Vector2(-40f, y - 34f));
                password.contentType = InputField.ContentType.Standard;
                password.interactable = false;

                Button createButton = CreateButton(root.transform, "CreateRoomButton", "CREATE ROOM", new Vector2(40f, 70f), new Vector2(260f, 118f), ButtonColor);
                Text status = CreateStatusText(root.transform, "StatusText", new Vector2(280f, 72f), new Vector2(-40f, 116f));

                CreateRoomPanelController controller = root.AddComponent<CreateRoomPanelController>();
                SerializedObject so = new SerializedObject(controller);
                so.FindProperty("roomNameInput").objectReferenceValue = roomName;
                so.FindProperty("mapDropdown").objectReferenceValue = map;
                so.FindProperty("modeDropdown").objectReferenceValue = mode;
                so.FindProperty("maxPlayersInput").objectReferenceValue = maxPlayers;
                so.FindProperty("publicPrivateToggle").objectReferenceValue = publicPrivate;
                so.FindProperty("passwordInput").objectReferenceValue = password;
                so.FindProperty("createRoomButton").objectReferenceValue = createButton;
                so.FindProperty("statusText").objectReferenceValue = status;
                so.FindProperty("defaultRoomName").stringValue = "My Room";
                so.FindProperty("defaultMap").stringValue = "mirage";
                so.FindProperty("defaultMode").stringValue = "Competitive";
                so.FindProperty("defaultMaxPlayers").intValue = 10;
                so.FindProperty("minPlayers").intValue = 2;
                so.FindProperty("maxPlayers").intValue = 16;
                so.FindProperty("defaultIsPublic").boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, "CreateRoomPanel.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static string BuildJoinRoomPanelPrefab()
        {
            GameObject root = CreatePanelRoot("JoinRoomPanel", new Vector2(560f, 360f));
            try
            {
                CreateHeader(root.transform, "Join Room");

                InputField joinCode = CreateLabeledInput(root.transform, "JoinCode", "Room Code", new Vector2(40f, -90f), new Vector2(-40f, -124f));
                InputField password = CreateLabeledInput(root.transform, "Password", "Password (Optional)", new Vector2(40f, -160f), new Vector2(-40f, -194f));
                password.contentType = InputField.ContentType.Standard;

                Button joinButton = CreateButton(root.transform, "JoinButton", "JOIN", new Vector2(40f, 58f), new Vector2(190f, 106f), ButtonColor);
                Button cancelButton = CreateButton(root.transform, "CancelButton", "CANCEL", new Vector2(210f, 58f), new Vector2(360f, 106f), SecondaryButtonColor);
                Button closeButton = CreateButton(root.transform, "CloseButton", "X", new Vector2(-74f, -18f), new Vector2(-28f, -54f), SecondaryButtonColor);
                AnchorTopRight(closeButton.GetComponent<RectTransform>(), new Vector2(46f, 36f), new Vector2(-28f, -36f));

                Text status = CreateStatusText(root.transform, "StatusText", new Vector2(40f, 18f), new Vector2(-40f, 48f));

                JoinRoomPanelController controller = root.AddComponent<JoinRoomPanelController>();
                SerializedObject so = new SerializedObject(controller);
                so.FindProperty("panelRoot").objectReferenceValue = root;
                so.FindProperty("joinCodeInput").objectReferenceValue = joinCode;
                so.FindProperty("passwordInput").objectReferenceValue = password;
                so.FindProperty("joinButton").objectReferenceValue = joinButton;
                so.FindProperty("cancelButton").objectReferenceValue = cancelButton;
                so.FindProperty("closeButton").objectReferenceValue = closeButton;
                so.FindProperty("statusText").objectReferenceValue = status;
                so.FindProperty("closeOnSuccess").boolValue = true;
                so.FindProperty("clearPasswordOnClose").boolValue = true;
                so.FindProperty("joinServiceBehaviour").objectReferenceValue = null;
                so.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, "JoinRoomPanel.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static string BuildAuthPanelPrefab()
        {
            GameObject root = CreatePanelRoot("AuthPanel", new Vector2(560f, 440f));
            try
            {
                CreateHeader(root.transform, "Account / UGS Auth");

                InputField username = CreateLabeledInput(root.transform, "Username", "Username", new Vector2(40f, -90f), new Vector2(-40f, -124f));
                InputField password = CreateLabeledInput(root.transform, "Password", "Password", new Vector2(40f, -160f), new Vector2(-40f, -194f));
                password.contentType = InputField.ContentType.Password;
                InputField displayName = CreateLabeledInput(root.transform, "DisplayName", "Display Name (Optional)", new Vector2(40f, -230f), new Vector2(-40f, -264f));

                Button signInBtn = CreateButton(root.transform, "SignInButton", "SIGN IN", new Vector2(40f, 70f), new Vector2(180f, 118f), ButtonColor);
                Button signUpBtn = CreateButton(root.transform, "SignUpButton", "SIGN UP", new Vector2(195f, 70f), new Vector2(335f, 118f), SecondaryButtonColor);
                Button anonBtn = CreateButton(root.transform, "AnonymousButton", "GUEST", new Vector2(350f, 70f), new Vector2(520f, 118f), SecondaryButtonColor);
                Text status = CreateStatusText(root.transform, "StatusText", new Vector2(40f, 20f), new Vector2(-40f, 54f));

                UgsAuthPanelController controller = root.AddComponent<UgsAuthPanelController>();
                controller.usernameInput = username;
                controller.passwordInput = password;
                controller.displayNameInput = displayName;
                controller.signUpBtn = signUpBtn;
                controller.signInBtn = signInBtn;
                controller.anonymousBtn = anonBtn;
                controller.statusText = status;

                return SavePrefab(root, "AuthPanel.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static string BuildPartyLobbyPanelPrefab()
        {
            GameObject root = CreatePanelRoot("PartyLobbyPanel", new Vector2(640f, 460f));
            try
            {
                CreateHeader(root.transform, "Party Lobby");

                Text memberList = CreateTextObject("MemberListText", root.transform, "No party members yet.", 16, LabelColor, TextAnchor.UpperLeft).GetComponent<Text>();
                SetAnchored(memberList.GetComponent<RectTransform>(), new Vector2(40f, -84f), new Vector2(600f, -230f));

                GameObject memberListContainer = CreateUiObject("MemberListContainer", root.transform, typeof(VerticalLayoutGroup));
                SetAnchored(memberListContainer.GetComponent<RectTransform>(), new Vector2(40f, -84f), new Vector2(600f, -230f));
                VerticalLayoutGroup memberLayout = memberListContainer.GetComponent<VerticalLayoutGroup>();
                memberLayout.spacing = 4f;
                memberLayout.childControlWidth = true;
                memberLayout.childControlHeight = true;
                memberLayout.childForceExpandWidth = true;
                memberLayout.childForceExpandHeight = false;

                GameObject memberEntryTemplate = CreateTextObject("MemberEntryTemplate", memberListContainer.transform, "Member", 16, LabelColor, TextAnchor.MiddleLeft);
                LayoutElement memberEntryLE = memberEntryTemplate.AddComponent<LayoutElement>();
                memberEntryLE.preferredHeight = 22f;
                memberEntryTemplate.SetActive(false);

                Text inviteCodeText = CreateTextObject("InviteCodeText", root.transform, "Code: -", 16, HeaderColor, TextAnchor.MiddleLeft).GetComponent<Text>();
                SetAnchored(inviteCodeText.GetComponent<RectTransform>(), new Vector2(40f, -244f), new Vector2(340f, -274f));

                Button copyInviteCodeBtn = CreateButton(root.transform, "CopyInviteCodeButton", "COPY CODE", new Vector2(350f, 186f), new Vector2(600f, 216f), SecondaryButtonColor);

                InputField joinCodeInput = CreateLabeledInput(root.transform, "JoinPartyCode", "Party Code", new Vector2(40f, -290f), new Vector2(-220f, -324f));
                Button joinByCodeBtn = CreateButton(root.transform, "JoinPartyButton", "JOIN", new Vector2(430f, 120f), new Vector2(600f, 158f), SecondaryButtonColor);

                Button createPartyBtn = CreateButton(root.transform, "CreatePartyButton", "CREATE PARTY", new Vector2(40f, 64f), new Vector2(210f, 110f), SecondaryButtonColor);
                Button readyBtn = CreateButton(root.transform, "ReadyButton", "READY", new Vector2(225f, 64f), new Vector2(395f, 110f), ButtonColor);
                Button startBtn = CreateButton(root.transform, "StartMatchButton", "START", new Vector2(410f, 64f), new Vector2(580f, 110f), ButtonColor);
                Text readyBtnText = readyBtn.GetComponentInChildren<Text>();
                Text startBtnText = startBtn.GetComponentInChildren<Text>();
                Text readyStatus = CreateStatusText(root.transform, "ReadyStatusText", new Vector2(40f, 34f), new Vector2(320f, 58f));
                Text status = CreateStatusText(root.transform, "StatusText", new Vector2(40f, 10f), new Vector2(-40f, 34f));

                PartyLobbyPanelController controller = root.AddComponent<PartyLobbyPanelController>();
                SerializedObject so = new SerializedObject(controller);
                so.FindProperty("memberListText").objectReferenceValue = memberList;
                so.FindProperty("memberListContainer").objectReferenceValue = memberListContainer.transform;
                so.FindProperty("memberEntryTemplate").objectReferenceValue = memberEntryTemplate.GetComponent<Text>();
                so.FindProperty("copyInviteCodeButton").objectReferenceValue = copyInviteCodeBtn;
                so.FindProperty("inviteCodeText").objectReferenceValue = inviteCodeText;
                so.FindProperty("joinCodeInputField").objectReferenceValue = joinCodeInput;
                so.FindProperty("joinByCodeButton").objectReferenceValue = joinByCodeBtn;
                so.FindProperty("createPartyButton").objectReferenceValue = createPartyBtn;
                so.FindProperty("readyButton").objectReferenceValue = readyBtn;
                so.FindProperty("readyButtonText").objectReferenceValue = readyBtnText;
                so.FindProperty("readyStatusText").objectReferenceValue = readyStatus;
                so.FindProperty("startButton").objectReferenceValue = startBtn;
                so.FindProperty("startButtonText").objectReferenceValue = startBtnText;
                so.FindProperty("statusText").objectReferenceValue = status;
                so.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, "PartyLobbyPanel.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static string BuildMatchFoundPanelPrefab()
        {
            GameObject root = CreatePanelRoot("MatchFoundPanel", new Vector2(460f, 280f));
            try
            {
                Text title = CreateTextObject("TitleText", root.transform, "MATCH FOUND", 26, HeaderColor, TextAnchor.MiddleCenter).GetComponent<Text>();
                SetAnchored(title.GetComponent<RectTransform>(), new Vector2(30f, -24f), new Vector2(430f, -64f));

                Text status = CreateTextObject("StatusText", root.transform, "Waiting for players...", 16, LabelColor, TextAnchor.MiddleCenter).GetComponent<Text>();
                SetAnchored(status.GetComponent<RectTransform>(), new Vector2(30f, -74f), new Vector2(430f, -108f));

                Text timer = CreateTextObject("TimerText", root.transform, "10s", 22, HeaderColor, TextAnchor.MiddleCenter).GetComponent<Text>();
                SetAnchored(timer.GetComponent<RectTransform>(), new Vector2(30f, -114f), new Vector2(430f, -148f));

                GameObject timerFillGo = CreateUiObject("TimerFill", root.transform, typeof(Image));
                SetAnchored(timerFillGo.GetComponent<RectTransform>(), new Vector2(30f, -158f), new Vector2(430f, -174f));
                Image timerFill = timerFillGo.GetComponent<Image>();
                timerFill.type = Image.Type.Filled;
                timerFill.fillMethod = Image.FillMethod.Horizontal;
                timerFill.fillOrigin = 0;
                timerFill.fillAmount = 1f;
                timerFill.color = new Color(0.35f, 0.85f, 1f, 1f);

                Button acceptBtn = CreateButton(root.transform, "AcceptButton", "ACCEPT", new Vector2(50f, 36f), new Vector2(220f, 88f), ButtonColor);
                Button declineBtn = CreateButton(root.transform, "DeclineButton", "DECLINE", new Vector2(240f, 36f), new Vector2(410f, 88f), SecondaryButtonColor);
                Text acceptBtnText = acceptBtn.GetComponentInChildren<Text>();

                MatchFoundPanelController controller = root.AddComponent<MatchFoundPanelController>();
                SerializedObject so = new SerializedObject(controller);
                so.FindProperty("panelRoot").objectReferenceValue = root;
                so.FindProperty("titleText").objectReferenceValue = title;
                so.FindProperty("statusText").objectReferenceValue = status;
                so.FindProperty("timerText").objectReferenceValue = timer;
                so.FindProperty("acceptButtonText").objectReferenceValue = acceptBtnText;
                so.FindProperty("acceptButton").objectReferenceValue = acceptBtn;
                so.FindProperty("declineButton").objectReferenceValue = declineBtn;
                so.FindProperty("timerFillImage").objectReferenceValue = timerFill;
                so.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, "MatchFoundPanel.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static string BuildMatchmakingPanelPrefab()
        {
            GameObject root = CreatePanelRoot("MatchmakingPanel", new Vector2(760f, 520f));
            try
            {
                CreateHeader(root.transform, "Matchmaking");

                Text selectedQueue = CreateTextObject("SelectedQueueText", root.transform, "Competitive", 24, HeaderColor, TextAnchor.UpperLeft).GetComponent<Text>();
                SetAnchored(selectedQueue.GetComponent<RectTransform>(), new Vector2(40f, -78f), new Vector2(360f, -48f));

                Text queueDesc = CreateTextObject("QueueDescriptionText", root.transform, "Ranked 5v5 competitive matchmaking.", 16, SubtleTextColor, TextAnchor.UpperLeft).GetComponent<Text>();
                SetAnchored(queueDesc.GetComponent<RectTransform>(), new Vector2(40f, -108f), new Vector2(720f, -82f));

                Button compButton = CreateButton(root.transform, "CompetitiveQueueButton", "Competitive", new Vector2(40f, -150f), new Vector2(200f, -196f), ButtonColor);
                Button premierButton = CreateButton(root.transform, "PremierQueueButton", "Premier", new Vector2(210f, -150f), new Vector2(370f, -196f), SecondaryButtonColor);
                Button wingmanButton = CreateButton(root.transform, "WingmanQueueButton", "Wingman", new Vector2(380f, -150f), new Vector2(540f, -196f), SecondaryButtonColor);
                Button dmButton = CreateButton(root.transform, "DeathmatchQueueButton", "Deathmatch", new Vector2(550f, -150f), new Vector2(710f, -196f), SecondaryButtonColor);

                Button searchButton = CreateButton(root.transform, "SearchButton", "FIND MATCH", new Vector2(40f, 78f), new Vector2(250f, 126f), ButtonColor);
                Button cancelButton = CreateButton(root.transform, "CancelButton", "CANCEL", new Vector2(270f, 78f), new Vector2(430f, 126f), SecondaryButtonColor);
                Text searchButtonText = searchButton.GetComponentInChildren<Text>();
                Text cancelButtonText = cancelButton.GetComponentInChildren<Text>();

                Text statusText = CreateStatusText(root.transform, "StatusText", new Vector2(40f, 140f), new Vector2(-40f, 170f));
                Text elapsed = CreateTextObject("ElapsedTimeText", root.transform, "Elapsed: 00:00", 16, LabelColor, TextAnchor.MiddleLeft).GetComponent<Text>();
                SetAnchored(elapsed.GetComponent<RectTransform>(), new Vector2(450f, 92f), new Vector2(590f, 120f));
                Text estimated = CreateTextObject("EstimatedTimeText", root.transform, "Estimated: 00:30", 16, LabelColor, TextAnchor.MiddleLeft).GetComponent<Text>();
                SetAnchored(estimated.GetComponent<RectTransform>(), new Vector2(590f, 92f), new Vector2(730f, 120f));

                GameObject searchingIndicator = CreateUiObject("SearchingIndicator", root.transform, typeof(Image));
                Image indicatorImage = searchingIndicator.GetComponent<Image>();
                indicatorImage.color = new Color(0.35f, 0.85f, 1f, 1f);
                SetAnchored(searchingIndicator.GetComponent<RectTransform>(), new Vector2(40f, 180f), new Vector2(70f, 210f));
                searchingIndicator.SetActive(false);

                Slider pingSlider = CreateLabeledSlider(root.transform, "PingFilter", "Max Ping", new Vector2(40f, -250f), new Vector2(-40f, -290f), 25, 200, 80, out Text pingValueText);

                MatchmakingPanelController controller = root.AddComponent<MatchmakingPanelController>();
                SerializedObject so = new SerializedObject(controller);
                so.FindProperty("panelRoot").objectReferenceValue = root;
                so.FindProperty("defaultQueueIndex").intValue = 0;
                so.FindProperty("selectedQueueText").objectReferenceValue = selectedQueue;
                so.FindProperty("queueDescriptionText").objectReferenceValue = queueDesc;
                so.FindProperty("searchButton").objectReferenceValue = searchButton;
                so.FindProperty("cancelButton").objectReferenceValue = cancelButton;
                so.FindProperty("searchButtonText").objectReferenceValue = searchButtonText;
                so.FindProperty("cancelButtonText").objectReferenceValue = cancelButtonText;
                so.FindProperty("statusText").objectReferenceValue = statusText;
                so.FindProperty("elapsedTimeText").objectReferenceValue = elapsed;
                so.FindProperty("estimatedTimeText").objectReferenceValue = estimated;
                so.FindProperty("searchingIndicator").objectReferenceValue = searchingIndicator;
                so.FindProperty("pingFilterSlider").objectReferenceValue = pingSlider;
                so.FindProperty("pingFilterValueText").objectReferenceValue = pingValueText;
                so.FindProperty("pingFilterMin").intValue = 25;
                so.FindProperty("pingFilterMax").intValue = 200;
                so.FindProperty("pingFilterDefault").intValue = 80;
                so.FindProperty("autoHideOnMatchFound").boolValue = false;
                so.FindProperty("matchFoundDisplaySeconds").floatValue = 2f;

                SerializedProperty queueOptions = so.FindProperty("queueOptions");
                queueOptions.arraySize = 4;
                ConfigureQueueOption(queueOptions.GetArrayElementAtIndex(0), UgsQueueIds.Competitive5v5, "Competitive", "Ranked 5v5 competitive matchmaking.", compButton);
                ConfigureQueueOption(queueOptions.GetArrayElementAtIndex(1), UgsQueueIds.Premier5v5, "Premier", "Premier 5v5 with pick/ban.", premierButton);
                ConfigureQueueOption(queueOptions.GetArrayElementAtIndex(2), UgsQueueIds.Wingman2v2, "Wingman", "Wingman 2v2 on a single bombsite.", wingmanButton);
                ConfigureQueueOption(queueOptions.GetArrayElementAtIndex(3), UgsQueueIds.Deathmatch, "Deathmatch", "Fast respawn warmup and aim practice.", dmButton);

                so.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, "MatchmakingPanel.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void ConfigureQueueOption(SerializedProperty element, string queueId, string displayName, string description, Button button)
        {
            if (element == null) return;
            element.FindPropertyRelative("queueId").stringValue = queueId;
            element.FindPropertyRelative("displayName").stringValue = displayName;
            element.FindPropertyRelative("description").stringValue = description;
            element.FindPropertyRelative("button").objectReferenceValue = button;
        }

        private static void EnsureFolders()
        {
            EnsureFolder("Assets/Prefabs");
            EnsureFolder("Assets/Prefabs/UI");
            EnsureFolder(PrefabRoot);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            string parent = Path.GetDirectoryName(path)?.Replace("\\", "/");
            string name = Path.GetFileName(path);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(name))
            {
                return;
            }

            if (!AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolder(parent);
            }

            if (!AssetDatabase.IsValidFolder(path))
            {
                AssetDatabase.CreateFolder(parent, name);
            }
        }

        private static string SavePrefab(GameObject root, string fileName)
        {
            string path = PrefabRoot + "/" + fileName;
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
            if (saved == null)
            {
                throw new InvalidOperationException("Failed to save prefab: " + path);
            }

            return path;
        }

        private static GameObject CreatePanelRoot(string name, Vector2 size)
        {
            GameObject root = CreateUiObject(name, null, typeof(Image));
            RectTransform rect = root.GetComponent<RectTransform>();
            rect.sizeDelta = size;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;

            Image bg = root.GetComponent<Image>();
            bg.color = PanelColor;
            return root;
        }

        private static void CreateHeader(Transform parent, string title)
        {
            Text header = CreateTextObject("Header", parent, title, 28, HeaderColor, TextAnchor.MiddleLeft).GetComponent<Text>();
            SetAnchored(header.rectTransform, new Vector2(28f, -18f), new Vector2(-28f, -56f));
        }

        private static GameObject CreateScrollView(Transform parent, string name, Vector2 offsetMin, Vector2 offsetMax)
        {
            GameObject scrollGo = CreateUiObject(name, parent, typeof(Image), typeof(ScrollRect));
            Image bg = scrollGo.GetComponent<Image>();
            bg.color = new Color(0.09f, 0.11f, 0.14f, 0.9f);
            Stretch(scrollGo.GetComponent<RectTransform>(), offsetMin, offsetMax);

            GameObject viewport = CreateUiObject("Viewport", scrollGo.transform, typeof(Image), typeof(Mask));
            Image viewportImage = viewport.GetComponent<Image>();
            viewportImage.color = new Color(1f, 1f, 1f, 0.02f);
            Mask mask = viewport.GetComponent<Mask>();
            mask.showMaskGraphic = false;
            Stretch(viewport.GetComponent<RectTransform>(), new Vector2(8f, 8f), new Vector2(-8f, -8f));

            GameObject content = CreateUiObject("Content", viewport.transform, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            RectTransform contentRect = content.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.anchoredPosition = Vector2.zero;
            contentRect.sizeDelta = new Vector2(0f, 0f);

            VerticalLayoutGroup vlg = content.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(8, 8, 8, 8);
            vlg.spacing = 8f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter fitter = content.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            ScrollRect scrollRect = scrollGo.GetComponent<ScrollRect>();
            scrollRect.viewport = viewport.GetComponent<RectTransform>();
            scrollRect.content = contentRect;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;

            return scrollGo;
        }

        private static InputField CreateLabeledInput(Transform parent, string name, string label, Vector2 offsetMin, Vector2 offsetMax)
        {
            GameObject labelGo = CreateTextObject(name + "Label", parent, label, 16, LabelColor, TextAnchor.LowerLeft);
            RectTransform labelRect = labelGo.GetComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0f, 1f);
            labelRect.anchorMax = new Vector2(1f, 1f);
            labelRect.offsetMin = new Vector2(offsetMin.x, offsetMin.y + 34f);
            labelRect.offsetMax = new Vector2(offsetMax.x, offsetMax.y + 24f);

            GameObject inputGo = CreateUiObject(name + "Input", parent, typeof(Image), typeof(InputField));
            RectTransform inputRect = inputGo.GetComponent<RectTransform>();
            inputRect.anchorMin = new Vector2(0f, 1f);
            inputRect.anchorMax = new Vector2(1f, 1f);
            inputRect.offsetMin = offsetMin;
            inputRect.offsetMax = offsetMax;

            Image bg = inputGo.GetComponent<Image>();
            bg.color = InputBgColor;

            Text text = CreateTextObject("Text", inputGo.transform, string.Empty, 16, HeaderColor, TextAnchor.MiddleLeft).GetComponent<Text>();
            Stretch(text.rectTransform, new Vector2(10f, 6f), new Vector2(-10f, -6f));

            Text placeholder = CreateTextObject("Placeholder", inputGo.transform, label, 16, new Color(0.7f, 0.7f, 0.7f, 0.75f), TextAnchor.MiddleLeft).GetComponent<Text>();
            Stretch(placeholder.rectTransform, new Vector2(10f, 6f), new Vector2(-10f, -6f));

            InputField input = inputGo.GetComponent<InputField>();
            input.textComponent = text;
            input.placeholder = placeholder;
            input.targetGraphic = bg;
            return input;
        }

        private static Dropdown CreateLabeledDropdown(Transform parent, string name, string label, Vector2 offsetMin, Vector2 offsetMax, List<string> options)
        {
            GameObject labelGo = CreateTextObject(name + "Label", parent, label, 16, LabelColor, TextAnchor.LowerLeft);
            RectTransform labelRect = labelGo.GetComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0f, 1f);
            labelRect.anchorMax = new Vector2(1f, 1f);
            labelRect.offsetMin = new Vector2(offsetMin.x, offsetMin.y + 34f);
            labelRect.offsetMax = new Vector2(offsetMax.x, offsetMax.y + 24f);

            GameObject dropGo = CreateUiObject(name + "Dropdown", parent, typeof(Image), typeof(Dropdown));
            RectTransform dropRect = dropGo.GetComponent<RectTransform>();
            dropRect.anchorMin = new Vector2(0f, 1f);
            dropRect.anchorMax = new Vector2(1f, 1f);
            dropRect.offsetMin = offsetMin;
            dropRect.offsetMax = offsetMax;
            dropGo.GetComponent<Image>().color = InputBgColor;

            Text caption = CreateTextObject("Label", dropGo.transform, options != null && options.Count > 0 ? options[0] : label, 16, HeaderColor, TextAnchor.MiddleLeft).GetComponent<Text>();
            Stretch(caption.rectTransform, new Vector2(10f, 6f), new Vector2(-28f, -6f));

            GameObject arrow = CreateTextObject("Arrow", dropGo.transform, "v", 16, HeaderColor, TextAnchor.MiddleCenter);
            RectTransform arrowRect = arrow.GetComponent<RectTransform>();
            arrowRect.anchorMin = new Vector2(1f, 0f);
            arrowRect.anchorMax = new Vector2(1f, 1f);
            arrowRect.sizeDelta = new Vector2(24f, 0f);
            arrowRect.anchoredPosition = new Vector2(-12f, 0f);

            GameObject template = CreateUiObject("Template", dropGo.transform, typeof(Image), typeof(ScrollRect));
            template.SetActive(false);
            RectTransform templateRect = template.GetComponent<RectTransform>();
            templateRect.anchorMin = new Vector2(0f, 0f);
            templateRect.anchorMax = new Vector2(1f, 0f);
            templateRect.pivot = new Vector2(0.5f, 1f);
            templateRect.anchoredPosition = new Vector2(0f, 2f);
            templateRect.sizeDelta = new Vector2(0f, 150f);
            template.GetComponent<Image>().color = new Color(0.14f, 0.16f, 0.20f, 1f);

            GameObject viewport = CreateUiObject("Viewport", template.transform, typeof(Image), typeof(Mask));
            Stretch(viewport.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);
            viewport.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.02f);
            viewport.GetComponent<Mask>().showMaskGraphic = false;

            GameObject content = CreateUiObject("Content", viewport.transform, typeof(RectTransform));
            RectTransform contentRect = content.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.anchoredPosition = Vector2.zero;
            contentRect.sizeDelta = new Vector2(0f, 28f);

            GameObject item = CreateUiObject("Item", content.transform, typeof(Toggle));
            RectTransform itemRect = item.GetComponent<RectTransform>();
            itemRect.anchorMin = new Vector2(0f, 0.5f);
            itemRect.anchorMax = new Vector2(1f, 0.5f);
            itemRect.sizeDelta = new Vector2(0f, 28f);
            Toggle itemToggle = item.GetComponent<Toggle>();

            GameObject itemBg = CreateUiObject("Item Background", item.transform, typeof(Image));
            Stretch(itemBg.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);
            Image itemBgImage = itemBg.GetComponent<Image>();
            itemBgImage.color = new Color(0.18f, 0.20f, 0.25f, 1f);

            GameObject itemCheck = CreateUiObject("Item Checkmark", item.transform, typeof(Image));
            SetAnchored(itemCheck.GetComponent<RectTransform>(), new Vector2(8f, -6f), new Vector2(24f, -22f));
            itemCheck.GetComponent<Image>().color = new Color(0.9f, 0.75f, 0.2f, 1f);

            GameObject itemLabelGo = CreateTextObject("Item Label", item.transform, "Option", 14, HeaderColor, TextAnchor.MiddleLeft);
            Stretch(itemLabelGo.GetComponent<RectTransform>(), new Vector2(30f, 2f), new Vector2(-10f, -2f));

            itemToggle.targetGraphic = itemBgImage;
            itemToggle.graphic = itemCheck.GetComponent<Image>();
            itemToggle.isOn = true;

            ScrollRect templateScroll = template.GetComponent<ScrollRect>();
            templateScroll.viewport = viewport.GetComponent<RectTransform>();
            templateScroll.content = contentRect;
            templateScroll.horizontal = false;
            templateScroll.vertical = true;

            Dropdown dropdown = dropGo.GetComponent<Dropdown>();
            dropdown.targetGraphic = dropGo.GetComponent<Image>();
            dropdown.captionText = caption;
            dropdown.itemText = itemLabelGo.GetComponent<Text>();
            dropdown.template = templateRect;
            dropdown.options.Clear();
            if (options != null)
            {
                for (int i = 0; i < options.Count; i++)
                {
                    dropdown.options.Add(new Dropdown.OptionData(options[i]));
                }
            }
            dropdown.value = 0;
            dropdown.RefreshShownValue();
            return dropdown;
        }

        private static Toggle CreateLabeledToggle(Transform parent, string name, string label, Vector2 offsetMin, Vector2 offsetMax, bool isOn)
        {
            GameObject toggleGo = CreateUiObject(name + "Toggle", parent, typeof(Toggle));
            RectTransform rect = toggleGo.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;

            GameObject bgGo = CreateUiObject("Background", toggleGo.transform, typeof(Image));
            SetAnchored(bgGo.GetComponent<RectTransform>(), new Vector2(0f, -2f), new Vector2(28f, -28f));
            Image bg = bgGo.GetComponent<Image>();
            bg.color = InputBgColor;

            GameObject checkGo = CreateUiObject("Checkmark", bgGo.transform, typeof(Image));
            Stretch(checkGo.GetComponent<RectTransform>(), new Vector2(5f, 5f), new Vector2(-5f, -5f));
            Image check = checkGo.GetComponent<Image>();
            check.color = new Color(0.35f, 0.85f, 0.45f, 1f);

            GameObject labelGo = CreateTextObject("Label", toggleGo.transform, label, 16, LabelColor, TextAnchor.MiddleLeft);
            Stretch(labelGo.GetComponent<RectTransform>(), new Vector2(36f, 0f), new Vector2(0f, 0f));

            Toggle toggle = toggleGo.GetComponent<Toggle>();
            toggle.targetGraphic = bg;
            toggle.graphic = check;
            toggle.isOn = isOn;
            return toggle;
        }

        private static Slider CreateLabeledSlider(Transform parent, string name, string label, Vector2 offsetMin, Vector2 offsetMax, float min, float max, float value, out Text valueText)
        {
            GameObject labelGo = CreateTextObject(name + "Label", parent, label, 16, LabelColor, TextAnchor.MiddleLeft);
            RectTransform labelRect = labelGo.GetComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0f, 1f);
            labelRect.anchorMax = new Vector2(0.5f, 1f);
            labelRect.offsetMin = new Vector2(offsetMin.x, offsetMin.y + 28f);
            labelRect.offsetMax = new Vector2(-10f, offsetMax.y + 22f);

            GameObject valueGo = CreateTextObject(name + "Value", parent, Mathf.RoundToInt(value) + " ms", 16, HeaderColor, TextAnchor.MiddleRight);
            RectTransform valueRect = valueGo.GetComponent<RectTransform>();
            valueRect.anchorMin = new Vector2(0.5f, 1f);
            valueRect.anchorMax = new Vector2(1f, 1f);
            valueRect.offsetMin = new Vector2(10f, offsetMin.y + 28f);
            valueRect.offsetMax = new Vector2(offsetMax.x, offsetMax.y + 22f);
            valueText = valueGo.GetComponent<Text>();

            GameObject sliderGo = CreateUiObject(name + "Slider", parent, typeof(Slider));
            RectTransform sliderRect = sliderGo.GetComponent<RectTransform>();
            sliderRect.anchorMin = new Vector2(0f, 1f);
            sliderRect.anchorMax = new Vector2(1f, 1f);
            sliderRect.offsetMin = offsetMin;
            sliderRect.offsetMax = offsetMax;

            GameObject background = CreateUiObject("Background", sliderGo.transform, typeof(Image));
            Stretch(background.GetComponent<RectTransform>(), new Vector2(0f, 8f), new Vector2(0f, -8f));
            background.GetComponent<Image>().color = new Color(0.22f, 0.24f, 0.28f, 1f);

            GameObject fillArea = CreateUiObject("Fill Area", sliderGo.transform, typeof(RectTransform));
            Stretch(fillArea.GetComponent<RectTransform>(), new Vector2(6f, 0f), new Vector2(-6f, 0f));

            GameObject fill = CreateUiObject("Fill", fillArea.transform, typeof(Image));
            Stretch(fill.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);
            fill.GetComponent<Image>().color = new Color(0.35f, 0.75f, 1f, 1f);

            GameObject handleArea = CreateUiObject("Handle Slide Area", sliderGo.transform, typeof(RectTransform));
            Stretch(handleArea.GetComponent<RectTransform>(), new Vector2(10f, 0f), new Vector2(-10f, 0f));

            GameObject handle = CreateUiObject("Handle", handleArea.transform, typeof(Image));
            RectTransform handleRect = handle.GetComponent<RectTransform>();
            handleRect.sizeDelta = new Vector2(18f, 0f);
            handle.GetComponent<Image>().color = HeaderColor;

            Slider slider = sliderGo.GetComponent<Slider>();
            slider.fillRect = fill.GetComponent<RectTransform>();
            slider.handleRect = handleRect;
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = true;
            slider.value = value;
            return slider;
        }

        private static Button CreateButton(Transform parent, string name, string label, Vector2 bottomLeft, Vector2 topRight, Color color)
        {
            GameObject buttonGo = CreateUiObject(name, parent, typeof(Image), typeof(Button));
            RectTransform rect = buttonGo.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 0f);
            rect.offsetMin = bottomLeft;
            rect.offsetMax = topRight;

            Image image = buttonGo.GetComponent<Image>();
            image.color = color;
            Button button = buttonGo.GetComponent<Button>();
            button.targetGraphic = image;

            Text text = CreateTextObject("Label", buttonGo.transform, label, 18, HeaderColor, TextAnchor.MiddleCenter).GetComponent<Text>();
            Stretch(text.rectTransform, Vector2.zero, Vector2.zero);
            return button;
        }

        private static Text CreateStatusText(Transform parent, string name, Vector2 offsetMin, Vector2 offsetMax)
        {
            Text text = CreateTextObject(name, parent, string.Empty, 15, SubtleTextColor, TextAnchor.MiddleLeft).GetComponent<Text>();
            RectTransform rect = text.rectTransform;
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            return text;
        }

        private static Text CreateRowText(Transform parent, string name, string value, int fontSize, Color color, float preferredWidth)
        {
            GameObject go = CreateTextObject(name, parent, value, fontSize, color, TextAnchor.MiddleLeft);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredWidth = preferredWidth;
            le.flexibleWidth = preferredWidth > 150f ? 1f : 0f;
            return go.GetComponent<Text>();
        }

        private static GameObject CreateTextObject(string name, Transform parent, string content, int fontSize, Color color, TextAnchor anchor)
        {
            GameObject go = CreateUiObject(name, parent, typeof(Text));
            Text text = go.GetComponent<Text>();
            text.font = GetBuiltinFont();
            text.text = content;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = anchor;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            return go;
        }

        private static GameObject CreateUiObject(string name, Transform parent, params Type[] components)
        {
            Type[] finalComponents = components != null && components.Length > 0 ? components : new[] { typeof(RectTransform) };
            bool hasRect = false;
            for (int i = 0; i < finalComponents.Length; i++)
            {
                if (typeof(RectTransform).IsAssignableFrom(finalComponents[i]))
                {
                    hasRect = true;
                    break;
                }
            }

            if (!hasRect)
            {
                Type[] withRect = new Type[finalComponents.Length + 1];
                withRect[0] = typeof(RectTransform);
                Array.Copy(finalComponents, 0, withRect, 1, finalComponents.Length);
                finalComponents = withRect;
            }

            GameObject go = new GameObject(name, finalComponents);
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }

            return go;
        }

        private static void Stretch(RectTransform rect, Vector2 offsetMin, Vector2 offsetMax)
        {
            if (rect == null) return;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        private static void SetAnchored(RectTransform rect, Vector2 offsetMin, Vector2 offsetMax)
        {
            if (rect == null) return;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        private static void AnchorTopRight(RectTransform rect, Vector2 size, Vector2 anchoredPosition)
        {
            if (rect == null) return;
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.sizeDelta = size;
            rect.anchoredPosition = anchoredPosition;
        }

        private static Font GetBuiltinFont()
        {
            if (_builtinFont != null)
            {
                return _builtinFont;
            }

            _builtinFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_builtinFont == null)
            {
                _builtinFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }

            if (_builtinFont == null)
            {
                _builtinFont = Font.CreateDynamicFontFromOSFont("Arial", 16);
            }

            return _builtinFont;
        }
    }
}
#endif
