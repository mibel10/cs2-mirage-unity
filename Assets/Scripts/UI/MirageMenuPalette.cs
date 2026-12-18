using UnityEngine;
using UnityEngine.UI;

namespace CS2Prototype.UI
{
    internal static class MirageMenuPalette
    {
        // Paleta mais limpa/CS2: fundo escuro neutro + acento laranja.
        internal static readonly Color Ink = new Color32(11, 14, 18, 255);
        internal static readonly Color Panel = new Color32(20, 24, 30, 245);
        internal static readonly Color Card = new Color32(32, 38, 46, 255);
        internal static readonly Color Line = new Color32(72, 84, 98, 255);
        internal static readonly Color Gold = new Color32(242, 163, 60, 255);   // acento CS2
        internal static readonly Color Paper = new Color32(245, 245, 240, 255);
        internal static readonly Color Quiet = new Color32(160, 175, 188, 255);
        internal static readonly Color Teal = new Color32(120, 210, 170, 255);
        internal static readonly Color Danger = new Color32(210, 90, 90, 255);

        internal static RectTransform Box(Transform parent,string name,Color color)
        {
            var node=new GameObject(name,typeof(RectTransform),typeof(Image));
            node.transform.SetParent(parent,false);
            var graphic=node.GetComponent<Image>();
            graphic.color=color;
            graphic.raycastTarget=false;
            return (RectTransform)node.transform;
        }
        internal static Text TextAt(Transform parent,string name,Font font,string value,int size,Color color,
            float x,float y,float width,float height,TextAnchor align=TextAnchor.MiddleLeft)
        {
            var node=new GameObject(name,typeof(RectTransform),typeof(Text));
            node.transform.SetParent(parent,false);
            var label=node.GetComponent<Text>();
            label.font=font;
            label.text=value;
            label.fontSize=size;
            label.color=color;
            label.alignment=align;
            label.supportRichText=false;
            label.raycastTarget=false;
            Position(label.rectTransform,x,y,width,height);
            return label;
        }
        internal static void Position(RectTransform rect,float x,float y,float width,float height)
        {
            if(rect==null) return;
            rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(0,1);
            rect.sizeDelta=new Vector2(width,height);
            rect.anchoredPosition=new Vector2(x,-y);
        }
        internal static void ColorSurface(Transform target,Color fill)
        {
            if(target!=null && target.TryGetComponent<Image>(out var g)) g.color=fill;
        }
        internal static void Style(Button b,string caption,Color fill,Color labelColor)
        {
            if(b==null) return;
            ColorSurface(b.transform,fill);
            var colors=b.colors;
            colors.normalColor=Color.white;
            colors.highlightedColor=new Color32(239,226,198,255);
            colors.selectedColor=new Color32(255,208,129,255);
            colors.pressedColor=new Color32(201,211,225,255);
            colors.disabledColor=new Color32(164,169,180,210);
            colors.fadeDuration=.1f;
            b.colors=colors;
            var text=b.GetComponentInChildren<Text>(true);
            if(text==null) return;
            if(caption!=null) text.text=caption;
            text.color=labelColor;
            text.resizeTextForBestFit=true;
            text.resizeTextMinSize=12;
            text.resizeTextMaxSize=Mathf.Max(15,text.fontSize);
            text.raycastTarget=false;
        }
    }
}
