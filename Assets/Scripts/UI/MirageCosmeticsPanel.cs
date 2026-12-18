using System.Collections;
using CS2Prototype.Audio;
using CS2Prototype.Weapons;
using UnityEngine;
using UnityEngine.UI;

namespace CS2Prototype.UI
{
    /// <summary>
    /// Cosmetics collection: knife model selection, weapon finishes and free case reveal.
    /// All items are cosmetic-only; case opening is free and odds are shown in-game.
    /// </summary>
    public sealed class MirageCosmeticsPanel : MonoBehaviour
    {
        private Font _font;
        private Text _equipped;
        private Text _result;
        private Text _odds;
        private Button _open;
        private Button _equipReward;
        private Button _skip;
        private readonly Button[] _knives = new Button[KnifeLoadout.Count];
        private readonly Button[] _finishes = new Button[WeaponSkinManager.Count];
        private RectTransform _reel;
        private RectTransform _lid;
        private ProceduralAudio _audio;
        private bool _rolling;
        private bool _ready;
        private WeaponSkinId _reward;
        private const float CardStride = 144f;
        private const int WinnerIndex = 24;

        public static void Install(MainMenuController menu)
        {
            if (menu == null || menu.skinsTabPanel == null)
                return;
            if (menu.skinsTabPanel.GetComponent<MirageCosmeticsPanel>() != null)
                return;

            MirageCosmeticsPanel panel = menu.skinsTabPanel.AddComponent<MirageCosmeticsPanel>();
            panel._font = menu.activeSkinLabel != null ? menu.activeSkinLabel.font : menu.playMapNameText?.font;
            panel.Build();
        }

        private void Build()
        {
            for (int i = 0; i < transform.childCount; i++)
                transform.GetChild(i).gameObject.SetActive(false);

            RectTransform rect = transform as RectTransform;
            if (rect != null)
                rect.sizeDelta = new Vector2(900f, 670f);

            _audio = FindFirstObjectByType<ProceduralAudio>();

            // Header
            Text eyebrow = Label(transform, "Eyebrow", "COLEÇÃO COSMÉTICA", 12, MirageMenuPalette.Gold, 24f, 16f, 420f, 20f);
            eyebrow.fontStyle = FontStyle.Bold;

            Text heading = Label(transform, "CollectionTitle", "FACA & ACABAMENTOS", 32, MirageMenuPalette.Paper, 24f, 38f, 860f, 42f);
            heading.fontStyle = FontStyle.Bold;

            _equipped = Label(transform, "Equipped", string.Empty, 14, MirageMenuPalette.Quiet, 24f, 82f, 860f, 24f);

            // Divider
            RectTransform rule = MirageMenuPalette.Box(transform, "Rule", MirageMenuPalette.Line);
            MirageMenuPalette.Position(rule, 24f, 112f, 852f, 1f);

            // Knives
            Label(transform, "KnifeTitle", "MODELO DA FACA", 13, MirageMenuPalette.Gold, 24f, 126f, 420f, 22f).fontStyle = FontStyle.Bold;
            Label(transform, "KnifeHint", "Apenas visual: mesmo dano, alcance e velocidade.", 12, MirageMenuPalette.Quiet, 24f, 148f, 520f, 20f);

            for (int i = 0; i < _knives.Length; i++)
            {
                KnifeModelId id = (KnifeModelId)i;
                int captured = i;
                _knives[i] = CreateButton(
                    transform,
                    "Knife-" + id,
                    KnifeLoadout.Name(id),
                    24f + i * 216f,
                    176f,
                    204f,
                    46f,
                    () =>
                    {
                        KnifeLoadout.Select((KnifeModelId)captured);
                        Refresh();
                        Click();
                    });
            }

            // Finishes
            Label(transform, "FinishTitle", "ACABAMENTOS", 13, MirageMenuPalette.Gold, 24f, 236f, 420f, 22f).fontStyle = FontStyle.Bold;
            Label(transform, "FinishHint", "Os acabamentos originais continuam liberados. Recompensas da caixa ficam salvas na coleção local.", 12, MirageMenuPalette.Quiet, 24f, 258f, 860f, 20f);

            for (int i = 0; i < _finishes.Length; i++)
            {
                WeaponSkinId id = (WeaponSkinId)i;
                int captured = i;
                float x = 24f + (i % 7) * 123f;
                float y = 286f + (i / 7) * 78f;
                Button button = CreateButton(transform, "Finish-" + id, string.Empty, x, y, 111f, 68f, () =>
                {
                    WeaponSkinManager.SetSkin((WeaponSkinId)captured);
                    Refresh();
                    Click();
                });
                _finishes[i] = button;
                CreateSwatch(button.transform, id, 6f, 6f, 99f, 28f);
                Text caption = Label(button.transform, "Name", WeaponSkinManager.GetSkinDisplayName(id), 10, MirageMenuPalette.Paper, 5f, 38f, 101f, 24f);
                caption.alignment = TextAnchor.MiddleCenter;
                caption.resizeTextForBestFit = true;
                caption.resizeTextMinSize = 9;
                caption.resizeTextMaxSize = 11;
            }

            // Case section
            RectTransform caseCard = MirageMenuPalette.Box(transform, "CaseCard", MirageMenuPalette.CardAlt);
            MirageMenuPalette.Position(caseCard, 24f, 448f, 852f, 206f);
            MirageMenuPalette.AddOutline(caseCard.gameObject, MirageMenuPalette.Line, new Vector2(1f, -1f));

            Text caseTitle = Label(caseCard, "CaseTitle", "CAIXA REATOR / GRATUITA", 20, MirageMenuPalette.Gold, 18f, 14f, 500f, 30f);
            caseTitle.fontStyle = FontStyle.Bold;

            _odds = Label(caseCard, "ExactOdds",
                "Chances exatas: Arctic 28% • Copper 24% • Verdant 16% • Monochrome 12% • Neon 8% • Solar 6% • Violet 4% • Reactor 2%",
                12, MirageMenuPalette.Quiet, 18f, 46f, 640f, 38f);
            _odds.verticalOverflow = VerticalWrapMode.Overflow;

            RectTransform caseBody = MirageMenuPalette.Box(caseCard, "CaseBody", MirageMenuPalette.Card);
            MirageMenuPalette.Position(caseBody, 700f, 18f, 132f, 44f);
            MirageMenuPalette.AddOutline(caseBody.gameObject, MirageMenuPalette.Line, new Vector2(1f, -1f));
            Text caseMark = Label(caseBody, "CaseMark", "R / 01", 18, MirageMenuPalette.Teal, 0f, 0f, 132f, 44f);
            caseMark.alignment = TextAnchor.MiddleCenter;
            caseMark.fontStyle = FontStyle.Bold;

            _lid = MirageMenuPalette.Box(caseCard, "CaseLid", MirageMenuPalette.Gold);
            MirageMenuPalette.Position(_lid, 695f, 10f, 142f, 8f);

            // Reel viewport
            RectTransform viewport = MirageMenuPalette.Box(caseCard, "CaseReelViewport", MirageMenuPalette.Ink);
            MirageMenuPalette.Position(viewport, 18f, 92f, 816f, 96f);
            viewport.gameObject.AddComponent<RectMask2D>();
            MirageMenuPalette.AddOutline(viewport.gameObject, new Color(0.20f, 0.28f, 0.36f, 1f), new Vector2(1f, -1f));

            _reel = new GameObject("AnimatedRewardReel", typeof(RectTransform)).GetComponent<RectTransform>();
            _reel.SetParent(viewport, false);
            MirageMenuPalette.Position(_reel, 0f, 0f, 32f * CardStride, 96f);
            FillReel(WeaponSkinId.ArcticCircuit);

            RectTransform cursor = MirageMenuPalette.Box(viewport, "ActualWinningPosition", MirageMenuPalette.Gold);
            MirageMenuPalette.Position(cursor, 407f, 0f, 2f, 96f);
            RectTransform cursorGlow = MirageMenuPalette.Box(viewport, "ActualWinningGlow", new Color(1f, 0.76f, 0.35f, 0.12f));
            MirageMenuPalette.Position(cursorGlow, 372f, 0f, 72f, 96f);

            _open = CreateButton(caseCard, "OpenFreeCase", "ABRIR CAIXA GRÁTIS", 18f, 198f, 220f, 42f, BeginOpening);
            _equipReward = CreateButton(caseCard, "EquipCaseReward", "EQUIPAR RESULTADO", 250f, 198f, 220f, 42f, () =>
            {
                WeaponSkinManager.SetSkin(_reward);
                Refresh();
                Click();
            });
            _skip = CreateButton(caseCard, "SkipCaseAnimation", "PULAR ANIMAÇÃO", 482f, 198f, 190f, 42f, SkipOpening);

            _result = Label(caseCard, "CaseResult", "Sem compras ou chaves pagas. Duplicatas não mudam as probabilidades.", 12, MirageMenuPalette.Quiet, 18f, 172f, 816f, 20f);

            _reward = CosmeticCaseInventory.LastReward;
            _ready = true;
            Refresh();
        }

        private void OnEnable()
        {
            KnifeLoadout.Changed += KnifeChanged;
            WeaponSkinManager.OnSkinChanged += SkinChanged;
            CosmeticCaseInventory.Changed += Refresh;
            if (_ready)
                Refresh();
        }

        private void OnDisable()
        {
            KnifeLoadout.Changed -= KnifeChanged;
            WeaponSkinManager.OnSkinChanged -= SkinChanged;
            CosmeticCaseInventory.Changed -= Refresh;
            if (_rolling)
            {
                StopAllCoroutines();
                Reveal();
            }
        }

        private void KnifeChanged(KnifeModelId id)
        {
            Refresh();
        }

        private void SkinChanged(WeaponSkinId id)
        {
            Refresh();
        }

        private void Refresh()
        {
            if (!_ready)
                return;

            if (_equipped != null)
            {
                _equipped.text = $"Equipado: {KnifeLoadout.Name(KnifeLoadout.Selected)}  /  {WeaponSkinManager.GetSkinDisplayName(WeaponSkinManager.ActiveSkin)}  •  Caixas abertas: {CosmeticCaseInventory.OpenedCount}";
            }

            for (int i = 0; i < _knives.Length; i++)
            {
                if (_knives[i] == null) continue;
                bool selected = i == (int)KnifeLoadout.Selected;
                MirageMenuPalette.Style(_knives[i], KnifeLoadout.Name((KnifeModelId)i), selected ? MirageMenuPalette.Gold : MirageMenuPalette.Card, selected ? MirageMenuPalette.Ink : MirageMenuPalette.Paper);
            }

            for (int i = 0; i < _finishes.Length; i++)
            {
                if (_finishes[i] == null) continue;
                bool owned = CosmeticCaseInventory.Owns((WeaponSkinId)i);
                bool active = i == (int)WeaponSkinManager.ActiveSkin;
                _finishes[i].interactable = owned;
                MirageMenuPalette.ColorSurface(_finishes[i].transform, active ? MirageMenuPalette.Gold : (owned ? MirageMenuPalette.Card : new Color(0.16f, 0.18f, 0.22f, 0.95f)));
                Text caption = _finishes[i].transform.Find("Name")?.GetComponent<Text>();
                if (caption != null)
                    caption.color = active ? MirageMenuPalette.Ink : (owned ? MirageMenuPalette.Paper : MirageMenuPalette.Quiet);
            }

            if (_open != null)
                _open.interactable = !_rolling;
            if (_skip != null)
                _skip.gameObject.SetActive(_rolling);
            if (_equipReward != null)
                _equipReward.interactable = !_rolling && CosmeticCaseInventory.OpenedCount > 0;
        }

        private void BeginOpening()
        {
            if (_rolling)
                return;

            try
            {
                _reward = CosmeticCaseInventory.OpenFreeCase();
            }
            catch (PlayerPrefsException)
            {
                if (_result != null)
                {
                    _result.text = "Não foi possível salvar a coleção local. A caixa não foi animada.";
                    _result.color = MirageMenuPalette.Danger;
                }
                return;
            }

            _rolling = true;
            FillReel(_reward);
            if (_result != null)
            {
                _result.text = "Resultado salvo. Você pode pular a animação sem perder o acabamento.";
                _result.color = MirageMenuPalette.Quiet;
            }
            Refresh();
            StartCoroutine(AnimateOpening());
        }

        private void FillReel(WeaponSkinId actualReward)
        {
            if (_reel == null)
                return;

            for (int i = _reel.childCount - 1; i >= 0; i--)
            {
                Transform child = _reel.GetChild(i);
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }

            for (int i = 0; i < 31; i++)
            {
                WeaponSkinId skin = i == WinnerIndex
                    ? actualReward
                    : CosmeticCaseCatalog.Roll(Random.Range(0, CosmeticCaseCatalog.TicketCount));

                RectTransform card = MirageMenuPalette.Box(_reel, "Reward-" + i, MirageMenuPalette.Card);
                MirageMenuPalette.Position(card, i * CardStride, 6f, 136f, 84f);
                MirageMenuPalette.AddOutline(card.gameObject, new Color(0.18f, 0.24f, 0.32f, 1f), new Vector2(1f, -1f));
                CreateSwatch(card, skin, 6f, 6f, 124f, 42f);
                Text finish = Label(card, "Finish", WeaponSkinManager.GetSkinDisplayName(skin), 12, WeaponSkinManager.Accent(skin), 6f, 52f, 124f, 26f);
                finish.alignment = TextAnchor.MiddleCenter;
                finish.resizeTextForBestFit = true;
                finish.resizeTextMinSize = 9;
                finish.resizeTextMaxSize = 12;
            }

            _reel.anchoredPosition = Vector2.zero;
        }

        private IEnumerator AnimateOpening()
        {
            const float seconds = 5.2f;
            float elapsed = 0f;
            int previousTick = -1;
            float destination = 407f - (WinnerIndex * CardStride + 68f);

            while (elapsed < seconds)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / seconds);
                float eased = 1f - Mathf.Pow(1f - t, 4f);
                if (_reel != null)
                    _reel.anchoredPosition = new Vector2(destination * eased, 0f);

                if (_lid != null)
                    _lid.anchoredPosition = new Vector2(695f, -10f + Mathf.Sin(Mathf.Clamp01(t * 5f) * Mathf.PI * 0.5f) * 18f);

                int tick = _reel != null ? Mathf.FloorToInt(-_reel.anchoredPosition.x / CardStride) : previousTick;
                if (tick != previousTick)
                {
                    previousTick = tick;
                    _audio?.PlaySound(SoundType.ScopeClick, 0.25f);
                }

                yield return null;
            }

            Reveal();
        }

        private void SkipOpening()
        {
            if (!_rolling)
                return;
            StopAllCoroutines();
            Reveal();
        }

        private void Reveal()
        {
            _rolling = false;
            if (_reel != null)
                _reel.anchoredPosition = new Vector2(407f - (WinnerIndex * CardStride + 68f), 0f);
            if (_lid != null)
                _lid.anchoredPosition = new Vector2(695f, -10f);
            if (_result != null)
            {
                _result.text = $"RECEBIDO: {WeaponSkinManager.GetSkinDisplayName(_reward)}  •  Salvo na coleção local.";
                _result.color = WeaponSkinManager.Accent(_reward);
            }
            _audio?.PlaySound(SoundType.BuySuccess, 0.7f);
            Refresh();
        }

        private void Click()
        {
            _audio?.PlaySound(SoundType.ScopeClick, 0.4f);
        }

        private Text Label(Transform parent, string name, string value, int size, Color color, float x, float y, float w, float h)
        {
            return MirageMenuPalette.TextAt(parent, name, _font, value, size, color, x, y, w, h);
        }

        private Button CreateButton(Transform parent, string name, string caption, float x, float y, float w, float h, UnityEngine.Events.UnityAction click)
        {
            RectTransform box = MirageMenuPalette.Box(parent, name, MirageMenuPalette.Card);
            MirageMenuPalette.Position(box, x, y, w, h);
            Image image = box.GetComponent<Image>();
            image.raycastTarget = true;
            Button button = box.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(click);

            Text label = Label(box, "Caption", caption, 13, MirageMenuPalette.Paper, 8f, 0f, w - 16f, h);
            label.alignment = TextAnchor.MiddleCenter;
            label.fontStyle = FontStyle.Bold;

            MirageMenuPalette.Style(button, caption, MirageMenuPalette.Card, MirageMenuPalette.Paper);
            return button;
        }

        private static void CreateSwatch(Transform parent, WeaponSkinId id, float x, float y, float w, float h)
        {
            GameObject node = new GameObject("OriginalFinishPreview", typeof(RectTransform), typeof(RawImage));
            node.transform.SetParent(parent, false);
            MirageMenuPalette.Position((RectTransform)node.transform, x, y, w, h);
            RawImage image = node.GetComponent<RawImage>();
            Material material = WeaponSkinManager.GetSkinMaterial(id);
            image.texture = material == null ? null : material.GetTexture(material.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex");
            image.color = material == null ? MirageMenuPalette.Line : Color.white;
            image.raycastTarget = false;
        }
    }
}
