using System.Collections;
using CS2Prototype.Audio;
using CS2Prototype.Weapons;
using UnityEngine;

namespace CS2Prototype.UI
{
    /// <summary>Selectable knife models, saved finishes and a free, truthful cosmetic-case reveal.</summary>
    public sealed class MirageCosmeticsPanel : MonoBehaviour
    {
        private Font font;
        private UnityEngine.UI.Text equipped, result, odds;
        private UnityEngine.UI.Button open, equipReward, skip;
        private readonly UnityEngine.UI.Button[] knives = new UnityEngine.UI.Button[KnifeLoadout.Count];
        private readonly UnityEngine.UI.Button[] finishes = new UnityEngine.UI.Button[WeaponSkinManager.Count];
        private RectTransform reel, lid;
        private ProceduralAudio audio;
        private bool rolling, ready;
        private WeaponSkinId reward;
        private const float CardStride = 144f;
        private const int WinnerIndex = 24;

        public static void Install(MainMenuController menu)
        {
            if (menu.skinsTabPanel == null || menu.skinsTabPanel.GetComponent<MirageCosmeticsPanel>() != null) return;
            var panel = menu.skinsTabPanel.AddComponent<MirageCosmeticsPanel>();
            panel.font = menu.activeSkinLabel != null ? menu.activeSkinLabel.font : menu.playMapNameText?.font;
            panel.Build();
        }

        private void Build()
        {
            foreach (Transform child in transform) child.gameObject.SetActive(false);
            var rect = transform as RectTransform;
            if (rect != null) rect.sizeDelta = new Vector2(900, 670);
            var heading = Label(transform, "CollectionTitle", "COLEÇÃO / REATOR", 30, MirageMenuPalette.Paper, 24, 20, 850, 42);
            heading.fontStyle = FontStyle.Bold;
            equipped = Label(transform, "Equipped", "", 14, MirageMenuPalette.Quiet, 24, 65, 850, 25);
            Label(transform, "KnifeTitle", "MODELO DA FACA  ·  MESMO DANO, ALCANCE E VELOCIDADE", 12,
                MirageMenuPalette.Gold, 24, 101, 850, 22);
            for (int i = 0; i < knives.Length; i++)
            {
                KnifeModelId id = (KnifeModelId)i;
                knives[i] = Button(transform, "Knife-" + id, KnifeLoadout.Name(id), 24 + i * 216, 130, 204, 47,
                    () => { KnifeLoadout.Select(id); Refresh(); Click(); });
            }
            Label(transform, "FinishTitle", "ACABAMENTOS  ·  OS SEIS ORIGINAIS CONTINUAM LIBERADOS", 12,
                MirageMenuPalette.Gold, 24, 187, 850, 22);
            for (int i = 0; i < finishes.Length; i++)
            {
                WeaponSkinId id = (WeaponSkinId)i;
                float x = 24 + (i % 7) * 123, y = 218 + (i / 7) * 77;
                var button = finishes[i] = Button(transform, "Finish-" + id, "", x, y, 111, 67,
                    () => { WeaponSkinManager.SetSkin(id); Refresh(); Click(); });
                Swatch(button.transform, id, 6, 5, 99, 27);
                var caption = Label(button.transform, "Name", WeaponSkinManager.GetSkinDisplayName(id), 11,
                    MirageMenuPalette.Paper, 5, 35, 101, 25);
                caption.alignment = TextAnchor.MiddleCenter;
                caption.resizeTextForBestFit = true; caption.resizeTextMinSize = 9; caption.resizeTextMaxSize = 11;
            }
            Label(transform, "CaseTitle", "CAIXA REATOR / GRATUITA", 17, MirageMenuPalette.Gold, 24, 383, 600, 27)
                .fontStyle = FontStyle.Bold;
            odds = Label(transform, "ExactOdds", "Arctic 28% · Copper 24% · Verdant 16% · Monochrome 12%\nNeon 8% · Solar 6% · Violet 4% · Reactor 2%", 12,
                MirageMenuPalette.Quiet, 24, 414, 640, 40);
            var body = MirageMenuPalette.Box(transform, "CaseBody", MirageMenuPalette.Card);
            MirageMenuPalette.Position(body, 696, 410, 165, 34);
            lid = MirageMenuPalette.Box(transform, "CaseLid", MirageMenuPalette.Gold);
            MirageMenuPalette.Position(lid, 691, 400, 175, 9);
            Label(body, "CaseMark", "R / 01", 18, MirageMenuPalette.Teal, 10, 2, 145, 30).alignment = TextAnchor.MiddleCenter;

            var viewport = MirageMenuPalette.Box(transform, "CaseReelViewport", MirageMenuPalette.Ink);
            MirageMenuPalette.Position(viewport, 24, 470, 852, 96);
            viewport.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            reel = new GameObject("AnimatedRewardReel", typeof(RectTransform)).GetComponent<RectTransform>();
            reel.SetParent(viewport, false);
            MirageMenuPalette.Position(reel, 0, 0, 32 * CardStride, 96);
            FillReel(WeaponSkinId.ArcticCircuit);
            var cursor = MirageMenuPalette.Box(viewport, "ActualWinningPosition", MirageMenuPalette.Gold);
            MirageMenuPalette.Position(cursor, 425, 0, 2, 96);
            open = Button(transform, "OpenFreeCase", "ABRIR CAIXA GRÁTIS", 24, 580, 234, 43, BeginOpening);
            equipReward = Button(transform, "EquipCaseReward", "EQUIPAR RESULTADO", 270, 580, 236, 43,
                () => { WeaponSkinManager.SetSkin(reward); Refresh(); Click(); });
            skip = Button(transform, "SkipCaseAnimation", "PULAR ANIMAÇÃO", 648, 580, 228, 43, SkipOpening);
            result = Label(transform, "CaseResult", "Sem compras ou chaves pagas. Duplicatas não mudam as probabilidades.", 12,
                MirageMenuPalette.Quiet, 24, 633, 852, 24);
            reward = CosmeticCaseInventory.LastReward;
            audio = FindFirstObjectByType<ProceduralAudio>();
            ready = true;
            Refresh();
        }

        private void OnEnable()
        {
            KnifeLoadout.Changed += KnifeChanged;
            WeaponSkinManager.OnSkinChanged += SkinChanged;
            CosmeticCaseInventory.Changed += Refresh;
            if (ready) Refresh();
        }
        private void OnDisable()
        {
            KnifeLoadout.Changed -= KnifeChanged;
            WeaponSkinManager.OnSkinChanged -= SkinChanged;
            CosmeticCaseInventory.Changed -= Refresh;
            if (rolling) { StopAllCoroutines(); Reveal(); }
        }
        private void KnifeChanged(KnifeModelId id) => Refresh();
        private void SkinChanged(WeaponSkinId id) => Refresh();

        private void Refresh()
        {
            if (!ready) return;
            equipped.text = KnifeLoadout.Name(KnifeLoadout.Selected) + "  /  " +
                WeaponSkinManager.GetSkinDisplayName(WeaponSkinManager.ActiveSkin) +
                "  ·  Caixas abertas: " + CosmeticCaseInventory.OpenedCount;
            for (int i = 0; i < knives.Length; i++)
                MirageMenuPalette.Style(knives[i], null, i == (int)KnifeLoadout.Selected ? MirageMenuPalette.Gold : MirageMenuPalette.Card,
                    i == (int)KnifeLoadout.Selected ? MirageMenuPalette.Ink : MirageMenuPalette.Paper);
            for (int i = 0; i < finishes.Length; i++)
            {
                finishes[i].interactable = CosmeticCaseInventory.Owns((WeaponSkinId)i);
                MirageMenuPalette.ColorSurface(finishes[i].transform,
                    i == (int)WeaponSkinManager.ActiveSkin ? MirageMenuPalette.Gold : MirageMenuPalette.Card);
            }
            open.interactable = !rolling;
            skip.gameObject.SetActive(rolling);
            equipReward.interactable = !rolling && CosmeticCaseInventory.OpenedCount > 0;
        }

        private void BeginOpening()
        {
            if (rolling) return;
            try { reward = CosmeticCaseInventory.OpenFreeCase(); }
            catch (PlayerPrefsException)
            {
                result.text = "Não foi possível salvar a coleção. A caixa não será animada.";
                return;
            }
            rolling = true;
            FillReel(reward);
            result.text = "Resultado salvo. Você pode pular ou sair sem perder o acabamento.";
            Refresh();
            StartCoroutine(AnimateOpening());
        }

        private void FillReel(WeaponSkinId actualReward)
        {
            foreach (Transform child in reel) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            for (int i = 0; i < 31; i++)
            {
                WeaponSkinId skin = i == WinnerIndex ? actualReward :
                    CosmeticCaseCatalog.Roll(Random.Range(0, CosmeticCaseCatalog.TicketCount));
                var card = MirageMenuPalette.Box(reel, "Reward-" + i, MirageMenuPalette.Card);
                MirageMenuPalette.Position(card, i * CardStride, 6, 136, 84);
                Swatch(card, skin, 5, 5, 126, 44);
                Label(card, "Finish", WeaponSkinManager.GetSkinDisplayName(skin), 12,
                    WeaponSkinManager.Accent(skin), 6, 52, 124, 27).alignment = TextAnchor.MiddleCenter;
            }
            reel.anchoredPosition = Vector2.zero;
        }

        private IEnumerator AnimateOpening()
        {
            const float seconds = 5.2f;
            float elapsed = 0;
            int previousTick = -1;
            float destination = 426 - (WinnerIndex * CardStride + 68);
            while (elapsed < seconds)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / seconds);
                float eased = 1 - Mathf.Pow(1 - t, 4);
                reel.anchoredPosition = new Vector2(destination * eased, 0);
                if (lid != null)
                    lid.anchoredPosition = new Vector2(691, -400 + Mathf.Sin(Mathf.Clamp01(t * 5) * Mathf.PI * .5f) * 22);
                int tick = Mathf.FloorToInt(-reel.anchoredPosition.x / CardStride);
                if (tick != previousTick) { previousTick = tick; audio?.PlaySound(SoundType.ScopeClick, .25f); }
                yield return null;
            }
            Reveal();
        }

        private void SkipOpening()
        {
            if (!rolling) return;
            StopAllCoroutines();
            Reveal();
        }
        private void Reveal()
        {
            rolling = false;
            if (reel != null) reel.anchoredPosition = new Vector2(426 - (WinnerIndex * CardStride + 68), 0);
            if (lid != null) lid.anchoredPosition = new Vector2(691, -400);
            if (result != null)
            {
                result.text = "RECEBIDO: " + WeaponSkinManager.GetSkinDisplayName(reward) + "  ·  Salvo na coleção local";
                result.color = WeaponSkinManager.Accent(reward);
            }
            audio?.PlaySound(SoundType.BuySuccess, .7f);
            Refresh();
        }

        private void Click() => audio?.PlaySound(SoundType.ScopeClick, .4f);
        private UnityEngine.UI.Text Label(Transform parent, string name, string value, int size, Color color,
            float x, float y, float w, float h) => MirageMenuPalette.TextAt(parent, name, font, value, size, color, x, y, w, h);

        private UnityEngine.UI.Button Button(Transform parent, string name, string caption, float x, float y,
            float w, float h, UnityEngine.Events.UnityAction click)
        {
            var box = MirageMenuPalette.Box(parent, name, MirageMenuPalette.Card);
            MirageMenuPalette.Position(box, x, y, w, h);
            box.GetComponent<UnityEngine.UI.Image>().raycastTarget = true;
            var button = box.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.onClick.AddListener(click);
            Label(box, "Caption", caption, 13, MirageMenuPalette.Paper, 6, 0, w - 12, h).alignment = TextAnchor.MiddleCenter;
            MirageMenuPalette.Style(button, null, MirageMenuPalette.Card, MirageMenuPalette.Paper);
            return button;
        }
        private static void Swatch(Transform parent, WeaponSkinId id, float x, float y, float w, float h)
        {
            var node = new GameObject("OriginalFinishPreview", typeof(RectTransform), typeof(UnityEngine.UI.RawImage));
            node.transform.SetParent(parent, false);
            MirageMenuPalette.Position((RectTransform)node.transform, x, y, w, h);
            var image = node.GetComponent<UnityEngine.UI.RawImage>();
            Material material = WeaponSkinManager.GetSkinMaterial(id);
            image.texture = material == null ? null : material.GetTexture(material.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex");
            image.color = material == null ? MirageMenuPalette.Line : Color.white;
            image.raycastTarget = false;
        }
    }
}
