using UnityEngine;

namespace CS2Prototype.UI
{
    // Small original schematic illustrations. No screenshots or external art.
    internal static class MirageMapPoster
    {
        public static string Tip(string id) => id switch
        {
            "astrolabio" => "Placas âmbar e azul mudam quais caminhos ficam abertos.",
            "doca9" => "Com a maré alta, usa as docas laterais para contornar o túnel.",
            "prisma" => "Ativa a segunda placa em até 12 segundos para alternar as diagonais.",
            "torre" => "Pise no azul para chamar o elevador. Entre na plataforma para viajar.",
            "expresso" => "As portas laterais conectam os três trens às plataformas A e B.",
            "horizonte" => "O vagão serve de cobertura móvel e para se alguém estiver no trilho.",
            "reactor" => "A fica no andar superior; B embaixo. Use a rampa ou Secreto para girar. A ventilação exige agachar.",
            "training" => "No treino, alterna os utilitários para praticar antes das rodadas.",
            "vertigo" => "Confere o radar quando trocar de nível.",
            "cache" => "Acompanha o radar e espera teu time antes de avançar.",
            _ => "Mantém um olho no radar para acompanhar teu time e o objetivo."
        };

        public static Texture2D Make(string id)
        {
            const int w=640,h=360;
            var pixels=new Color32[w*h];
            Color32 sky=new Color32(100,68,61,255);
            Color32 dark=new Color32(22,27,38,255);
            Color32 mid=new Color32(54,58,69,255);
            Color32 hot=new Color32(240,167,92,255);
            if(id=="astrolabio"){sky=new Color32(91,66,52,255);dark=new Color32(28,24,35,255);}
            if(id=="doca9"){sky=new Color32(47,84,101,255);hot=new Color32(127,218,225,255);}
            if(id=="prisma"){sky=new Color32(66,62,117,255);hot=new Color32(234,140,183,255);}
            if(id=="horizonte"){sky=new Color32(117,63,55,255);hot=new Color32(255,199,118,255);}
            if(id=="training"){sky=new Color32(72,99,78,255);hot=new Color32(175,213,118,255);}
            if(id=="reactor"){sky=new Color32(64,111,138,255);hot=new Color32(237,173,60,255);}
            for(int y=0;y<h;y++)
            {
                Color32 c=Color32.Lerp(dark,sky,y/(float)h);
                for(int x=0;x<w;x++) pixels[y*w+x]=c;
            }
            void Rect(int x,int y,int dx,int dy,Color32 c)
            {
                for(int row=Mathf.Max(0,y);row<Mathf.Min(h,y+dy);row++)
                    for(int col=Mathf.Max(0,x);col<Mathf.Min(w,x+dx);col++) pixels[row*w+col]=c;
            }
            void Disc(int x,int y,int r,Color32 c)
            {
                for(int row=-r;row<=r;row++)
                {
                    int hw=Mathf.FloorToInt(Mathf.Sqrt(r*r-row*row));
                    Rect(x-hw,y+row,hw*2+1,1,c);
                }
            }
            void Line(int x,int y,int u,int v,int thickness,Color32 c)
            {
                int steps=Mathf.Max(Mathf.Abs(u-x),Mathf.Abs(v-y));
                for(int n=0;n<=steps;n++)
                {
                    float k=steps>0?(float)n/steps:0;
                    Rect(Mathf.RoundToInt(Mathf.Lerp(x,u,k)),Mathf.RoundToInt(Mathf.Lerp(y,v,k)),thickness,thickness,c);
                }
            }
            Rect(0,0,w,100,dark);
            Disc(495,243,52,Color32.Lerp(sky,hot,.53f));
            switch(id)
            {
                case "torre":
                    Rect(326,90,30,126,mid); Rect(533,90,30,126,mid);
                    Rect(292,211,300,18,hot); Rect(402,90,7,195,dark); Rect(494,90,7,195,dark);
                    Rect(407,131,87,52,mid); Rect(407,130,87,7,hot);
                    Line(299,98,240,218,6,mid); Line(570,98,625,218,6,mid);
                    break;
                case "expresso":
                    for (int i=0; i<3; i++)
                    {
                        int x = 243+i*130;
                        Rect(x,104,124,84,mid); Rect(x,174,124,6,hot);
                        Rect(x+46,104,32,62,dark);
                        for (int j=0; j<2; j++)
                        {
                            Rect(x+8+j*78,136,30,26,sky);
                            Disc(x+22+j*78,99,10,dark);
                        }
                    }
                    Rect(225,86,401,4,hot);
                    break;
                case "reactor":
                    Rect(306,95,264,135,mid);Rect(321,105,233,110,new Color32(90,128,147,255));
                    Rect(342,114,183,70,dark);Rect(356,115,26,58,new Color32(163,65,53,255));Rect(440,115,26,58,new Color32(163,65,53,255));
                    Rect(315,220,245,9,hot);Line(320,229,372,260,5,dark);Line(372,260,514,260,5,dark);Line(514,260,563,229,5,dark);
                    Rect(578,95,38,122,new Color32(133,168,181,255));Disc(597,215,19,new Color32(180,204,211,255));
                    Line(290,94,618,94,3,hot);Rect(519,126,12,76,hot);
                    break;
                case "astrolabio":
                    Rect(330,84,220,69,mid); Disc(443,151,100,mid); Rect(332,102,218,43,mid);
                    Line(386,154,505,229,7,dark); Line(398,161,507,230,3,hot);
                    Rect(377,82,17,63,hot); Rect(489,82,16,63,hot); Rect(294,94,294,5,hot);
                    break;
                case "doca9":
                    for(int i=0;i<7;i++) Rect(265+i*45,110+((i*37)%70),42,67,mid);
                    Rect(278,140,337,44,dark); Rect(305,143,278,5,hot);
                    for(int i=0;i<5;i++) Line(248+i*11,46+i*9,586-i*9,46+i*9,2,Color32.Lerp(dark,hot,.43f));
                    break;
                case "prisma":
                    for(int i=0;i<4;i++)
                    {
                        int x=326+i*64; Rect(x,102,38,100+i%2*36,mid);
                        Line(x,102,x+17,244,4,hot); Line(x+20,103,x+37,206,3,new Color32(138,214,238,255));
                    }
                    Line(318,106,533,245,2,hot); Line(325,241,530,103,2,new Color32(138,214,238,255));
                    break;
                case "horizonte":
                    Rect(317,95,259,102,mid); Rect(329,204,216,12,dark); Rect(317,103,259,6,hot);
                    for(int i=0;i<5;i++){Rect(340+i*43,148,32,30,dark); Disc(354+i*43,93,10,dark);}
                    for(int i=0;i<7;i++) Rect(265+i*51,70,31,3,hot); Rect(255,74,356,3,mid);
                    break;
                case "training":
                    for(int i=0;i<4;i++){Disc(345+i*68,152+i%2*26,28,mid); Disc(345+i*68,152+i%2*26,17,hot); Disc(345+i*68,152+i%2*26,10,dark);}
                    break;
                case "vertigo":
                    for(int i=0;i<4;i++){Rect(290+i*62,90,58,48+i*39,mid); Rect(293+i*62,134+i*39,49,3,hot);}
                    Line(520,93,520,291,6,dark); Line(382,287,589,287,5,dark);
                    break;
                case "cache":
                    for(int i=0;i<4;i++){Rect(297+i*68,95,58,61+((i*39)%74),mid); Rect(297+i*68,109,57,4,hot);}
                    Rect(280,91,305,4,hot); break;
                default:
                    Rect(377,96,188,88,mid); Disc(466,176,49,mid); Rect(450,94,31,73,dark);
                    Rect(534,99,35,140,dark); Rect(531,231,41,9,hot); Rect(305,102,304,3,hot);
                    break;
            }
            Texture2D tex=new Texture2D(w,h,TextureFormat.RGBA32,false) { name="Mirage — Ilustração de mapa", filterMode=FilterMode.Bilinear };
            tex.SetPixels32(pixels);
            tex.Apply(false,true);
            return tex;
        }
    }
}
