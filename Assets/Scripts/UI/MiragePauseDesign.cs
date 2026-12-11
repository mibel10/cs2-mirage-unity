using CS2Prototype.Core;
using CS2Prototype.Multiplayer;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static CS2Prototype.UI.MirageMenuPalette;

namespace CS2Prototype.UI
{
    [DisallowMultipleComponent]
    public sealed class MiragePauseDesign : MonoBehaviour
    {
        private MainMenuController controller;
        private GameManager game;
        private RectTransform surface, card;
        private Text title, mode, context, note;
        private Button[] actions;
        private CanvasGroup fade;
        private Rect previous;
        private int visibleMask=-1;
        private float refreshAt;

        internal void Setup(MainMenuController menu)
        {
            controller=menu;
            surface=transform as RectTransform;
            card=transform.Find("PauseBox") as RectTransform;
            if(surface==null || card==null) { enabled=false; return; }
            game=FindFirstObjectByType<GameManager>();
            var oldTitle=card.Find("PauseTitle")?.GetComponent<Text>();
            var font=oldTitle!=null ? oldTitle.font : menu.playMapNameText?.font;
            if(oldTitle!=null) oldTitle.gameObject.SetActive(false);
            ColorSurface(surface,new Color32(5,9,15,170));
            ColorSurface(card,Panel);
            var top=card.Find("PauseTopAccent");
            if(top!=null) ColorSurface(top,Gold);
            var code=TextAt(card,"PauseEyebrow",font,"MIRAGE  /  CONTROLE DA SESSÃO",15,Gold,40,31,390,24);
            code.fontStyle=FontStyle.Bold;
            title=TextAt(card,"PauseHeading",font,"PAUSA",50,Paper,39,66,410,60);
            title.fontStyle=FontStyle.Bold;
            title.resizeTextForBestFit=true;
            title.resizeTextMinSize=30;
            title.resizeTextMaxSize=50;
            mode=TextAt(card,"PauseMode",font,"",15,Teal,41,133,410,26);
            context=TextAt(card,"PauseCurrentMap",font,"",18,Quiet,41,169,410,30);
            var line=Box(card,"PauseDivider",Line);
            Position(line,40,213,440,1);
            note=TextAt(card,"PauseFooter",font,"",14,Quiet,41,578,439,42);
            actions=new[]{menu.resumeBtn,menu.pauseSettingsBtn,menu.pauseKeybindsBtn,
                menu.pauseCopyCodeBtn,menu.backToMenuBtn,menu.pauseQuitBtn};
            string[] labels={"CONTINUAR","AJUSTES E MIRA","CONTROLES","COPIAR CONVITE","VOLTAR AO MENU","SAIR DO JOGO"};
            for(int i=0;i<actions.Length;i++)
                Style(actions[i],labels[i],i==0?Gold:i==5?new Color32(69,35,42,255):Card,i==0?Ink:Paper);
            fade=card.GetComponent<CanvasGroup>();
            if(fade==null) fade=card.gameObject.AddComponent<CanvasGroup>();
            ReadSession(); Relayout();
        }

        private void OnEnable()
        {
            if(controller==null) return;
            if(fade!=null) fade.alpha=.66f;
            refreshAt=0; visibleMask=-1;
            if(EventSystem.current!=null && controller.resumeBtn!=null
                && controller.resumeBtn.gameObject.activeInHierarchy && controller.resumeBtn.IsInteractable())
                EventSystem.current.SetSelectedGameObject(controller.resumeBtn.gameObject);
        }

        private void LateUpdate()
        {
            if(card==null || actions==null) return;
            if(Time.unscaledTime>=refreshAt)
            {
                refreshAt=Time.unscaledTime+.4f;
                ReadSession();
            }
            int mask=0;
            for(int i=0;i<actions.Length;i++) if(actions[i]!=null && actions[i].gameObject.activeSelf) mask|=1<<i;
            if(mask!=visibleMask || previous!=surface.rect) Relayout();
            if(fade!=null && fade.alpha<1) fade.alpha=Mathf.MoveTowards(fade.alpha,1,Time.unscaledDeltaTime*2.5f);
        }

        private void Relayout()
        {
            previous=surface.rect;
            float w=previous.width,h=previous.height;
            if(w<1||h<1) return;
            float scale=Mathf.Clamp(Mathf.Min((w-34f)/520f,(h-34f)/650f),.05f,1f);
            card.anchorMin=card.anchorMax=new Vector2(w>=1120?Mathf.Max(.20f,(260f*scale+24)/w):.5f,.5f);
            card.pivot=new Vector2(.5f,.5f);
            card.anchoredPosition=Vector2.zero;
            card.sizeDelta=new Vector2(520,650);
            card.localScale=new Vector3(scale,scale,1);
            visibleMask=0;
            int row=0;
            for(int i=0;i<actions.Length;i++)
            {
                var action=actions[i];
                if(action==null || !action.gameObject.activeSelf) continue;
                visibleMask|=1<<i;
                Position(action.transform as RectTransform,40,232+row++*54,440,45);
            }
        }

        private void ReadSession()
        {
            if(title==null) return;
            bool online=game?.IsOnlineMatch==true || OnlineMultiplayerManager.Instance?.IsOnlineActive==true;
            title.text=online?"MENU DA PARTIDA":"PAUSA";
            mode.text=online?"●  AO VIVO  /  MENU NÃO PAUSA":"●  SESSÃO LOCAL  /  PAUSADA";
            mode.color = online ? Gold : Teal;
            string map=game?.ActiveMap?.displayName ?? "MIRAGE";
            int round=game?.RoundNumber ?? 0;
            context.text=round>0?$"{map}   ·   RODADA {round:00}":map;
            note.text=online?"A rodada continua. Feche este menu para voltar aos controles.":"A sessão local está pausada. Continue quando estiver pronto.";
        }
    }
}
