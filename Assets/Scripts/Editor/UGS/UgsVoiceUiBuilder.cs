#if UNITY_EDITOR
using System.IO;
using CS2Prototype.UI.UGS;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace CS2Prototype.Editor.UGS
{
    /// <summary>
    /// Builds voice, chat, and scoreboard voice UI prefabs for UGS/Vivox integration.
    /// Menu items are idempotent in output location (overwrites prefab assets at fixed paths).
    /// </summary>
    public static class UgsVoiceUiBuilder
    {
        private const string MenuRoot = "CS2 Prototype/UGS/Voice UI/";
        private const string PrefabFolder = "Assets/Prefabs/UI/UGS";
        private const string VoiceSettingsPrefabPath = PrefabFolder + "/VoiceSettingsPanel.prefab";
        private const string ChatPrefabPath = PrefabFolder + "/ChatPanel.prefab";
        private const string ScoreboardVoicePrefabPath = PrefabFolder + "/ScoreboardVoicePanel.prefab";
        private const string VoiceHudPrefabPath = PrefabFolder + "/VoiceHudPanel.prefab";

        [MenuItem(MenuRoot + "Build All Voice UI Prefabs")]
        public static void BuildAll()
        {
            string voice = BuildVoiceSettingsPanelPrefab();
            string chat = BuildChatPanelPrefab();
            string scoreboard = BuildScoreboardVoicePanelPrefab();
            string voiceHud = BuildVoiceHudPanelPrefab();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string message =
                "Built UGS voice UI prefabs:\n" +
                "- " + voice + "\n" +
                "- " + chat + "\n" +
                "- " + scoreboard + "\n" +
                "- " + voiceHud;

            Debug.Log("[UgsVoiceUiBuilder] " + message.Replace("\n", " | "));
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("UGS Voice UI Builder", message, "OK");
        }

        [MenuItem(MenuRoot + "Build Voice Settings Panel Prefab")]
        public static void BuildVoiceSettingsPanelMenu()
        {
            string path = BuildVoiceSettingsPanelPrefab();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ShowSingleResult(path);
        }

        [MenuItem(MenuRoot + "Build Chat Panel Prefab")]
        public static void BuildChatPanelMenu()
        {
            string path = BuildChatPanelPrefab();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ShowSingleResult(path);
        }

        [MenuItem(MenuRoot + "Build Scoreboard Voice Panel Prefab")]
        public static void BuildScoreboardVoicePanelMenu()
        {
            string path = BuildScoreboardVoicePanelPrefab();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ShowSingleResult(path);
        }

        private static string BuildVoiceSettingsPanelPrefab()
        {
            EnsureFolder(PrefabFolder);

            GameObject root = CreateUiRoot("VoiceSettingsPanel", new Vector2(520f, 360f));
            try
            {
            Image rootBg = root.AddComponent<Image>();
            rootBg.color = new Color(0.08f, 0.08f, 0.1f, 0.95f);

            VerticalLayoutGroup layout = root.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(16, 16, 16, 16);
            layout.spacing = 10f;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;

            CreateText(root.transform, "TitleText", "Voice Settings", 28, FontStyle.Bold, TextAnchor.MiddleLeft, 40f);

            GameObject enabledRow = CreateRow(root.transform, "VoiceEnabledRow", 34f);
            Toggle voiceEnabledToggle = CreateLabeledToggle(enabledRow.transform, "VoiceEnabledToggle", "Enable Voice", true);

            GameObject pttRow = CreateRow(root.transform, "PushToTalkRow", 34f);
            Toggle pushToTalkToggle = CreateLabeledToggle(pttRow.transform, "PushToTalkToggle", "Push To Talk", false);

            GameObject sttRow = CreateRow(root.transform, "SttEnabledRow", 34f);
            Toggle sttEnabledToggle = CreateLabeledToggle(sttRow.transform, "SttEnabledToggle", "Speech-To-Text (Opt-In)", false);

            GameObject volumeRow = CreateRow(root.transform, "VoiceVolumeRow", 52f);
            Slider voiceVolumeSlider = CreateLabeledSlider(volumeRow.transform, "VoiceVolumeSlider", "Voice Volume", 0f, 1f, 1f);

            GameObject micRow = CreateRow(root.transform, "MicSensitivityRow", 52f);
            Slider micSensitivitySlider = CreateLabeledSlider(micRow.transform, "MicSensitivitySlider", "Mic Sensitivity", 0f, 1f, 0.5f);

            Text voiceStatusText = CreateText(root.transform, "VoiceStatusText", "Voice: Open Mic | Vol 100% | STT Off", 18, FontStyle.Normal, TextAnchor.MiddleLeft, 30f);
            voiceStatusText.color = new Color(0.8f, 0.9f, 1f, 1f);

            MainMenuVoiceSettingsController controller = root.AddComponent<MainMenuVoiceSettingsController>();
            WireVoiceSettingsController(controller, root, voiceEnabledToggle, pushToTalkToggle, sttEnabledToggle, voiceVolumeSlider, micSensitivitySlider, voiceStatusText);

            return SavePrefab(root, VoiceSettingsPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static string BuildChatPanelPrefab()
        {
            EnsureFolder(PrefabFolder);

            GameObject root = CreateUiRoot("ChatPanel", new Vector2(560f, 320f));
            try
            {
            Image rootBg = root.AddComponent<Image>();
            rootBg.color = new Color(0.05f, 0.05f, 0.07f, 0.92f);

            VerticalLayoutGroup layout = root.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 12, 12);
            layout.spacing = 8f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            CreateText(root.transform, "TitleText", "Chat", 24, FontStyle.Bold, TextAnchor.MiddleLeft, 32f);

            GameObject channelTabsRow = CreateRow(root.transform, "ChannelTabsRow", 34f);
            Button teamTabButton = CreateButton(channelTabsRow.transform, "TeamTabButton", "TEAM", new Vector2(96f, 34f));
            Button allTabButton = CreateButton(channelTabsRow.transform, "AllTabButton", "ALL", new Vector2(96f, 34f));
            Text channelIndicatorText = CreateText(channelTabsRow.transform, "ChannelIndicatorText", "Channel: ALL (/all)", 16, FontStyle.Normal, TextAnchor.MiddleLeft, 24f);
            LayoutElement channelIndicatorLE = channelIndicatorText.gameObject.GetComponent<LayoutElement>();
            if (channelIndicatorLE == null) channelIndicatorLE = channelIndicatorText.gameObject.AddComponent<LayoutElement>();
            channelIndicatorLE.flexibleWidth = 1f;

            GameObject scrollGo = CreateUiObject("MessageScrollView", root.transform);
            LayoutElement scrollLayout = scrollGo.AddComponent<LayoutElement>();
            scrollLayout.flexibleHeight = 1f;
            scrollLayout.minHeight = 180f;
            Image scrollBg = scrollGo.AddComponent<Image>();
            scrollBg.color = new Color(0.1f, 0.1f, 0.12f, 0.9f);
            ScrollRect scrollRect = scrollGo.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;

            GameObject viewport = CreateUiObject("Viewport", scrollGo.transform);
            Image viewportImage = viewport.AddComponent<Image>();
            viewportImage.color = new Color(1f, 1f, 1f, 0.02f);
            Mask viewportMask = viewport.AddComponent<Mask>();
            viewportMask.showMaskGraphic = false;
            StretchRect(viewport.GetComponent<RectTransform>());

            GameObject content = CreateUiObject("Content", viewport.transform);
            RectTransform contentRect = content.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.offsetMin = Vector2.zero;
            contentRect.offsetMax = Vector2.zero;
            VerticalLayoutGroup contentLayout = content.AddComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset(8, 8, 8, 8);
            contentLayout.spacing = 4f;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;
            ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scrollRect.viewport = viewport.GetComponent<RectTransform>();
            scrollRect.content = contentRect;

            Text messageTemplate = CreateText(content.transform, "MessageTemplate", "[Team] Player: Message", 18, FontStyle.Normal, TextAnchor.UpperLeft, 24f);
            messageTemplate.gameObject.SetActive(false);

            GameObject inputRow = CreateRow(root.transform, "InputRow", 36f);
            HorizontalLayoutGroup inputLayout = inputRow.GetComponent<HorizontalLayoutGroup>();
            inputLayout.spacing = 8f;

            GameObject inputGo = CreateUiObject("ChatInputField", inputRow.transform);
            LayoutElement inputLE = inputGo.AddComponent<LayoutElement>();
            inputLE.flexibleWidth = 1f;
            inputLE.minHeight = 34f;
            Image inputBg = inputGo.AddComponent<Image>();
            inputBg.color = new Color(0.15f, 0.15f, 0.18f, 1f);
            InputField inputField = inputGo.AddComponent<InputField>();
            Text inputText = CreateText(inputGo.transform, "Text", string.Empty, 18, FontStyle.Normal, TextAnchor.MiddleLeft, 0f);
            StretchRect(inputText.rectTransform, 10f, 6f, -10f, -6f);
            Text placeholder = CreateText(inputGo.transform, "Placeholder", "Type a message...", 18, FontStyle.Italic, TextAnchor.MiddleLeft, 0f);
            placeholder.color = new Color(1f, 1f, 1f, 0.45f);
            StretchRect(placeholder.rectTransform, 10f, 6f, -10f, -6f);
            inputField.textComponent = inputText;
            inputField.placeholder = placeholder;
            inputField.targetGraphic = inputBg;

            Button sendButton = CreateButton(inputRow.transform, "SendButton", "Send", new Vector2(96f, 34f));

            Text chatStatusText = CreateText(root.transform, "StatusText", string.Empty, 16, FontStyle.Normal, TextAnchor.MiddleLeft, 24f);

            // Name important objects for runtime lookup/wiring by future controllers.
            scrollGo.name = "ChatScrollView";
            content.name = "ChatContent";
            inputField.name = "ChatInputField";
            sendButton.name = "SendButton";

            Text chatLogText = CreateText(content.transform, "ChatLogText", string.Empty, 16, FontStyle.Normal, TextAnchor.UpperLeft, 0f);
            chatLogText.horizontalOverflow = HorizontalWrapMode.Wrap;
            chatLogText.verticalOverflow = VerticalWrapMode.Overflow;

            ChatPanelController chatController = root.AddComponent<ChatPanelController>();
            SerializedObject chatSo = new SerializedObject(chatController);
            chatSo.Update();
            SetObjectRef(chatSo, "panelRoot", root);
            SetObjectRef(chatSo, "chatWindowRoot", root);
            SetObjectRef(chatSo, "chatLogText", chatLogText);
            SetObjectRef(chatSo, "scrollRect", scrollRect);
            SetObjectRef(chatSo, "chatInput", inputField);
            SetObjectRef(chatSo, "sendButton", sendButton);
            SetObjectRef(chatSo, "teamTabButton", teamTabButton);
            SetObjectRef(chatSo, "allTabButton", allTabButton);
            SetObjectRef(chatSo, "channelIndicatorText", channelIndicatorText);
            SetObjectRef(chatSo, "statusText", chatStatusText);
            chatSo.ApplyModifiedPropertiesWithoutUndo();

            return SavePrefab(root, ChatPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static string BuildVoiceHudPanelPrefab()
        {
            EnsureFolder(PrefabFolder);

            GameObject root = CreateUiRoot("VoiceHudPanel", new Vector2(260f, 180f));
            try
            {
            RectTransform rootRect = root.GetComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(0f, 0.5f);
            rootRect.anchorMax = new Vector2(0f, 0.5f);
            rootRect.pivot = new Vector2(0f, 0.5f);
            rootRect.anchoredPosition = new Vector2(20f, 0f);

            VerticalLayoutGroup layout = root.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(8, 8, 8, 8);
            layout.spacing = 6f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            GameObject localRow = CreateRow(root.transform, "LocalVoiceRow", 28f);
            GameObject iconGo = CreateUiObject("LocalSpeakingIcon", localRow.transform);
            Image iconImage = iconGo.AddComponent<Image>();
            iconImage.color = new Color(0.3f, 1f, 0.4f, 1f);
            LayoutElement iconLe = iconGo.AddComponent<LayoutElement>();
            iconLe.preferredWidth = 22f;
            iconLe.preferredHeight = 22f;
            Text localLabel = CreateText(localRow.transform, "LocalVoiceLabel", "MIC", 14, FontStyle.Bold, TextAnchor.MiddleLeft, 24f);
            localLabel.color = Color.white;
            iconGo.SetActive(false);

            GameObject speakersRoot = CreateUiObject("SpeakerListRoot", root.transform);
            VerticalLayoutGroup speakersLayout = speakersRoot.AddComponent<VerticalLayoutGroup>();
            speakersLayout.spacing = 4f;
            speakersLayout.childControlWidth = true;
            speakersLayout.childControlHeight = true;
            speakersLayout.childForceExpandWidth = true;
            speakersLayout.childForceExpandHeight = false;

            // Template entry cloned at runtime by VoiceHudController (icon + label;
            // UpdateSpeakerLabel looks up the first Text in children).
            GameObject speakerEntry = CreateUiObject("SpeakerEntryTemplate", speakersRoot.transform);
            LayoutElement entryLE = speakerEntry.AddComponent<LayoutElement>();
            entryLE.preferredHeight = 24f;
            Image entryBg = speakerEntry.AddComponent<Image>();
            entryBg.color = new Color(0.12f, 0.14f, 0.18f, 0.95f);
            HorizontalLayoutGroup entryLayout = speakerEntry.AddComponent<HorizontalLayoutGroup>();
            entryLayout.spacing = 6f;
            entryLayout.padding = new RectOffset(6, 6, 2, 2);
            entryLayout.childAlignment = TextAnchor.MiddleLeft;
            entryLayout.childControlWidth = true;
            entryLayout.childControlHeight = true;
            entryLayout.childForceExpandWidth = false;
            entryLayout.childForceExpandHeight = false;
            GameObject entryIcon = CreateUiObject("SpeakerIcon", speakerEntry.transform);
            LayoutElement entryIconLE = entryIcon.AddComponent<LayoutElement>();
            entryIconLE.preferredWidth = 18f;
            entryIconLE.preferredHeight = 18f;
            Image entryIconImage = entryIcon.AddComponent<Image>();
            entryIconImage.color = new Color(0.3f, 1f, 0.4f, 1f);
            Text entryLabel = CreateText(speakerEntry.transform, "SpeakerNameText", "Speaker", 14, FontStyle.Bold, TextAnchor.MiddleLeft, 24f);
            entryLabel.color = Color.white;
            LayoutElement entryLabelLE = entryLabel.gameObject.GetComponent<LayoutElement>();
            if (entryLabelLE == null) entryLabelLE = entryLabel.gameObject.AddComponent<LayoutElement>();
            entryLabelLE.flexibleWidth = 1f;
            speakerEntry.SetActive(false);

            VoiceHudController controller = root.AddComponent<VoiceHudController>();
            SerializedObject so = new SerializedObject(controller);
            so.Update();
            SetObjectRef(so, "localSpeakingIcon", iconGo);
            SetObjectRef(so, "localSpeakingImage", iconImage);
            SetObjectRef(so, "speakerListRoot", speakersRoot.transform);
            SetObjectRef(so, "speakerEntryPrefab", speakerEntry);
            so.ApplyModifiedPropertiesWithoutUndo();

            return SavePrefab(root, VoiceHudPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static string BuildScoreboardVoicePanelPrefab()
        {
            EnsureFolder(PrefabFolder);

            GameObject root = CreateUiRoot("ScoreboardVoicePanel", new Vector2(640f, 420f));
            try
            {
            Image bg = root.AddComponent<Image>();
            bg.color = new Color(0.07f, 0.07f, 0.09f, 0.94f);

            VerticalLayoutGroup layout = root.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(14, 14, 14, 14);
            layout.spacing = 8f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            ScoreboardVoiceController voiceController = root.AddComponent<ScoreboardVoiceController>();

            CreateText(root.transform, "TitleText", "Scoreboard Voice", 26, FontStyle.Bold, TextAnchor.MiddleLeft, 36f);

            GameObject header = CreateRow(root.transform, "HeaderRow", 28f);
            CreateHeaderCell(header.transform, "PlayerHeader", "Player", 1f);
            CreateHeaderCell(header.transform, "MuteHeader", "Mute", 0f, 90f);
            CreateHeaderCell(header.transform, "VolumeHeader", "Volume", 0f, 180f);

            GameObject rowTemplate = CreateScoreboardVoiceRowTemplate(root.transform);
            rowTemplate.name = "PlayerVoiceRowTemplate";
            rowTemplate.SetActive(false);

            GameObject hint = CreateUiObject("HintTextContainer", root.transform);
            LayoutElement hintLE = hint.AddComponent<LayoutElement>();
            hintLE.preferredHeight = 24f;
            Text hintText = CreateText(hint.transform, "HintText", "Template row: duplicate for each player and wire mute/volume to ScoreboardVoiceController.", 14, FontStyle.Italic, TextAnchor.MiddleLeft, 24f);
            hintText.color = new Color(1f, 1f, 1f, 0.55f);
            StretchRect(hintText.rectTransform);

            // Keep a reference object name for discoverability in editor.
            voiceController.name = "ScoreboardVoicePanel";

            return SavePrefab(root, ScoreboardVoicePrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static GameObject CreateScoreboardVoiceRowTemplate(Transform parent)
        {
            GameObject row = CreateRow(parent, "PlayerVoiceRow", 40f);
            Image rowBg = row.AddComponent<Image>();
            rowBg.color = new Color(1f, 1f, 1f, 0.04f);

            HorizontalLayoutGroup hg = row.GetComponent<HorizontalLayoutGroup>();
            hg.padding = new RectOffset(8, 8, 4, 4);
            hg.spacing = 8f;
            hg.childAlignment = TextAnchor.MiddleLeft;

            Text playerName = CreateText(row.transform, "PlayerNameText", "PlayerName", 18, FontStyle.Normal, TextAnchor.MiddleLeft, 0f);
            LayoutElement nameLE = playerName.gameObject.AddComponent<LayoutElement>();
            nameLE.flexibleWidth = 1f;
            nameLE.minWidth = 120f;

            Toggle muteToggle = CreateLabeledToggle(row.transform, "MuteToggle", "Mute", false);
            LayoutElement muteLE = muteToggle.GetComponent<LayoutElement>();
            if (muteLE == null) muteLE = muteToggle.gameObject.AddComponent<LayoutElement>();
            muteLE.preferredWidth = 90f;
            muteLE.flexibleWidth = 0f;

            Slider volumeSlider = CreateLabeledSlider(row.transform, "VolumeSlider", string.Empty, 0f, 1f, 1f);
            LayoutElement sliderLE = volumeSlider.GetComponent<LayoutElement>();
            if (sliderLE == null) sliderLE = volumeSlider.gameObject.AddComponent<LayoutElement>();
            sliderLE.preferredWidth = 180f;
            sliderLE.flexibleWidth = 0f;

            // Add simple component hooks by name; runtime wiring can be done by UI code.
            row.name = "PlayerVoiceRowTemplate";
            return row;
        }

        private static void WireVoiceSettingsController(
            MainMenuVoiceSettingsController controller,
            GameObject settingsRoot,
            Toggle voiceEnabledToggle,
            Toggle pushToTalkToggle,
            Toggle sttEnabledToggle,
            Slider voiceVolumeSlider,
            Slider micSensitivitySlider,
            Text voiceStatusText)
        {
            if (controller == null)
            {
                return;
            }

            SerializedObject so = new SerializedObject(controller);
            so.Update();
            SetObjectRef(so, "voiceEnabledToggle", voiceEnabledToggle);
            SetObjectRef(so, "pushToTalkToggle", pushToTalkToggle);
            SetObjectRef(so, "sttEnabledToggle", sttEnabledToggle);
            SetObjectRef(so, "voiceVolumeSlider", voiceVolumeSlider);
            SetObjectRef(so, "micSensitivitySlider", micSensitivitySlider);
            SetObjectRef(so, "voiceStatusText", voiceStatusText);
            SetObjectRef(so, "settingsRoot", settingsRoot);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetObjectRef(SerializedObject so, string propertyName, Object value)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
            }
            else
            {
                Debug.LogWarning($"[UgsVoiceUiBuilder] Serialized property '{propertyName}' was not found on '{so.targetObject?.GetType().Name}'; reference not wired.");
            }
        }

        private static GameObject CreateUiRoot(string name, Vector2 size)
        {
            GameObject root = new GameObject(name, typeof(RectTransform));
            RectTransform rect = root.GetComponent<RectTransform>();
            rect.sizeDelta = size;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            return root;
        }

        private static GameObject CreateUiObject(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.localScale = Vector3.one;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }

            return go;
        }

        private static GameObject CreateRow(Transform parent, string name, float preferredHeight)
        {
            GameObject row = CreateUiObject(name, parent);
            HorizontalLayoutGroup hg = row.AddComponent<HorizontalLayoutGroup>();
            hg.spacing = 8f;
            hg.childAlignment = TextAnchor.MiddleLeft;
            hg.childControlWidth = true;
            hg.childControlHeight = true;
            hg.childForceExpandHeight = false;
            hg.childForceExpandWidth = true;

            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredHeight = preferredHeight;
            return row;
        }

        private static Text CreateText(Transform parent, string name, string text, int fontSize, FontStyle style, TextAnchor anchor, float preferredHeight)
        {
            GameObject go = CreateUiObject(name, parent);
            Text uiText = go.AddComponent<Text>();
            uiText.text = text;
            uiText.fontSize = fontSize;
            uiText.fontStyle = style;
            uiText.alignment = anchor;
            uiText.color = Color.white;
            uiText.horizontalOverflow = HorizontalWrapMode.Wrap;
            uiText.verticalOverflow = VerticalWrapMode.Overflow;
            uiText.font = GetBuiltinFont();

            if (preferredHeight > 0f)
            {
                LayoutElement le = go.AddComponent<LayoutElement>();
                le.preferredHeight = preferredHeight;
            }

            return uiText;
        }

        private static void CreateHeaderCell(Transform parent, string name, string label, float flexibleWidth, float preferredWidth = 0f)
        {
            Text text = CreateText(parent, name, label, 16, FontStyle.Bold, TextAnchor.MiddleLeft, 0f);
            LayoutElement le = text.gameObject.GetComponent<LayoutElement>();
            if (le == null) le = text.gameObject.AddComponent<LayoutElement>();
            le.flexibleWidth = flexibleWidth;
            if (preferredWidth > 0f)
            {
                le.preferredWidth = preferredWidth;
            }
        }

        private static Toggle CreateLabeledToggle(Transform parent, string name, string label, bool isOn)
        {
            GameObject go = CreateUiObject(name, parent);
            HorizontalLayoutGroup hg = go.AddComponent<HorizontalLayoutGroup>();
            hg.spacing = 8f;
            hg.childAlignment = TextAnchor.MiddleLeft;
            hg.childControlHeight = true;
            hg.childControlWidth = true;
            hg.childForceExpandWidth = false;
            hg.childForceExpandHeight = false;

            LayoutElement rootLE = go.AddComponent<LayoutElement>();
            rootLE.preferredHeight = 30f;
            rootLE.flexibleWidth = 1f;

            GameObject box = CreateUiObject("Background", go.transform);
            LayoutElement boxLE = box.AddComponent<LayoutElement>();
            boxLE.preferredWidth = 24f;
            boxLE.preferredHeight = 24f;
            Image boxImage = box.AddComponent<Image>();
            boxImage.color = new Color(0.2f, 0.2f, 0.25f, 1f);

            GameObject check = CreateUiObject("Checkmark", box.transform);
            Image checkImage = check.AddComponent<Image>();
            checkImage.color = new Color(0.3f, 0.85f, 0.45f, 1f);
            StretchRect(check.GetComponent<RectTransform>(), 4f, 4f, -4f, -4f);

            Toggle toggle = go.AddComponent<Toggle>();
            toggle.targetGraphic = boxImage;
            toggle.graphic = checkImage;
            toggle.isOn = isOn;

            if (!string.IsNullOrEmpty(label))
            {
                Text labelText = CreateText(go.transform, "Label", label, 18, FontStyle.Normal, TextAnchor.MiddleLeft, 0f);
                LayoutElement labelLE = labelText.gameObject.AddComponent<LayoutElement>();
                labelLE.flexibleWidth = 1f;
            }

            return toggle;
        }

        private static Slider CreateLabeledSlider(Transform parent, string name, string label, float min, float max, float value)
        {
            GameObject go = CreateUiObject(name, parent);
            VerticalLayoutGroup vg = go.AddComponent<VerticalLayoutGroup>();
            vg.spacing = 2f;
            vg.childControlWidth = true;
            vg.childControlHeight = true;
            vg.childForceExpandWidth = true;
            vg.childForceExpandHeight = false;

            LayoutElement rootLE = go.AddComponent<LayoutElement>();
            rootLE.preferredHeight = string.IsNullOrEmpty(label) ? 28f : 48f;
            rootLE.flexibleWidth = 1f;

            if (!string.IsNullOrEmpty(label))
            {
                CreateText(go.transform, "Label", label, 16, FontStyle.Normal, TextAnchor.MiddleLeft, 20f);
            }

            GameObject sliderGo = CreateUiObject("Slider", go.transform);
            LayoutElement sliderLE = sliderGo.AddComponent<LayoutElement>();
            sliderLE.preferredHeight = 24f;
            sliderLE.flexibleWidth = 1f;
            Image sliderBg = sliderGo.AddComponent<Image>();
            sliderBg.color = new Color(0.18f, 0.18f, 0.22f, 1f);

            GameObject fillArea = CreateUiObject("Fill Area", sliderGo.transform);
            StretchRect(fillArea.GetComponent<RectTransform>(), 6f, 0f, -6f, 0f);
            GameObject fill = CreateUiObject("Fill", fillArea.transform);
            Image fillImage = fill.AddComponent<Image>();
            fillImage.color = new Color(0.25f, 0.6f, 0.95f, 1f);
            RectTransform fillRect = fill.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = new Vector2(0f, 1f);
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;

            GameObject handleArea = CreateUiObject("Handle Slide Area", sliderGo.transform);
            StretchRect(handleArea.GetComponent<RectTransform>(), 10f, 0f, -10f, 0f);
            GameObject handle = CreateUiObject("Handle", handleArea.transform);
            Image handleImage = handle.AddComponent<Image>();
            handleImage.color = Color.white;
            RectTransform handleRect = handle.GetComponent<RectTransform>();
            handleRect.sizeDelta = new Vector2(16f, 0f);
            handleRect.anchorMin = new Vector2(0f, 0f);
            handleRect.anchorMax = new Vector2(0f, 1f);

            Slider slider = sliderGo.AddComponent<Slider>();
            slider.fillRect = fillRect;
            slider.handleRect = handleRect;
            slider.targetGraphic = handleImage;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.value = value;

            return slider;
        }

        private static Button CreateButton(Transform parent, string name, string label, Vector2 size)
        {
            GameObject go = CreateUiObject(name, parent);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredWidth = size.x;
            le.preferredHeight = size.y;

            Image image = go.AddComponent<Image>();
            image.color = new Color(0.22f, 0.45f, 0.8f, 1f);
            Button button = go.AddComponent<Button>();
            button.targetGraphic = image;

            Text text = CreateText(go.transform, "Label", label, 18, FontStyle.Bold, TextAnchor.MiddleCenter, 0f);
            StretchRect(text.rectTransform);
            return button;
        }

        private static void StretchRect(RectTransform rect, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            if (rect == null)
            {
                return;
            }

            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(right, top);
            rect.localScale = Vector3.one;
        }

        private static Font GetBuiltinFont()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
            {
                font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }

            return font;
        }

        private static string SavePrefab(GameObject root, string prefabPath)
        {
            EnsureFolder(Path.GetDirectoryName(prefabPath)?.Replace("\\", "/"));
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            if (prefab == null)
            {
                throw new System.InvalidOperationException("Failed to save prefab: " + prefabPath);
            }

            EditorUtility.SetDirty(prefab);
            Debug.Log("[UgsVoiceUiBuilder] Saved prefab: " + prefabPath);
            return prefabPath;
        }

        private static void EnsureFolder(string folderPath)
        {
            if (string.IsNullOrEmpty(folderPath))
            {
                return;
            }

            string normalized = folderPath.Replace("\\", "/");
            if (AssetDatabase.IsValidFolder(normalized))
            {
                return;
            }

            string[] parts = normalized.Split('/');
            if (parts.Length == 0 || parts[0] != "Assets")
            {
                Directory.CreateDirectory(Path.Combine(Directory.GetCurrentDirectory(), normalized));
                return;
            }

            string current = "Assets";
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }

        private static void ShowSingleResult(string path)
        {
            Debug.Log("[UgsVoiceUiBuilder] Built UGS voice UI prefab: " + path);
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("UGS Voice UI Builder", "Built prefab:\n" + path, "OK");
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab != null)
            {
                Selection.activeObject = prefab;
            }
        }
    }
}
#endif
