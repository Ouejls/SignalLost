using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SignalLost.Prototypes.ProtoB
{
    // One-block version 4-L QR, byte mode, mask 0. Every LAN pairing URL fits its 78-byte payload.
    internal static class PairingQr
    {
        public static Texture2D Create(string url)
        {
            byte[] payload = Encoding.UTF8.GetBytes(url);
            if (payload.Length > 78) return null;
            var bits = new List<bool>(640);
            void Append(int value, int count)
            {
                for (int bit = count - 1; bit >= 0; bit--) bits.Add(((value >> bit) & 1) != 0);
            }
            Append(4, 4); Append(payload.Length, 8);
            foreach (var b in payload) Append(b, 8);
            Append(0, 4);
            var words = new byte[100];
            for (int i = 0; i < bits.Count; i++) if (bits[i]) words[i / 8] |= (byte)(128 >> (i % 8));
            for (int i = bits.Count / 8, pad = 0; i < 80; i++, pad++) words[i] = (byte)(pad % 2 == 0 ? 236 : 17);
            var divisor = new byte[21];
            divisor[0] = 1;
            int root = 1;
            for (int d = 0; d < 20; d++)
            {
                for (int i = d + 1; i > 0; i--) divisor[i] ^= (byte)Multiply(divisor[i-1], root);
                root = Multiply(root, 2);
            }
            var remainder = (byte[])words.Clone();
            for (int i = 0; i < 80; i++)
            {
                int lead = remainder[i];
                for (int j = 0; j <= 20; j++) remainder[i+j] ^= (byte)Multiply(divisor[j], lead);
            }
            Array.Copy(remainder, 80, words, 80, 20);
            const int n = 33;
            var cells = new bool[n,n];
            var reserved = new bool[n,n];
            void Put(int x,int y,bool dark)
            {
                if (x<0 || x>=n || y<0 || y>=n) return;
                cells[x,y]=dark; reserved[x,y]=true;
            }
            for (int i=0;i<n;i++) { Put(6,i,i%2==0); Put(i,6,i%2==0); }
            void Square(int cx,int cy,int radius,bool finder)
            {
                for (int y=-radius;y<=radius;y++)
                    for (int x=-radius;x<=radius;x++)
                    {
                        int d=Math.Max(Math.Abs(x),Math.Abs(y));
                        Put(cx+x,cy+y,finder ? d<=1 || d==3 : d!=1);
                    }
            }
            Square(3,3,4,true); Square(n-4,3,4,true); Square(3,n-4,4,true); Square(26,26,2,false);
            bool Format(int i) => ((0x77c4 >> i) & 1) != 0;
            for(int i=0;i<6;i++) Put(8,i,Format(i));
            Put(8,7,Format(6)); Put(8,8,Format(7)); Put(7,8,Format(8));
            for(int i=9;i<15;i++) Put(14-i,8,Format(i));
            for(int i=0;i<8;i++) Put(n-1-i,8,Format(i));
            for(int i=8;i<15;i++) Put(8,n-15+i,Format(i));
            Put(8,n-8,true);
            int index=0;
            bool up=true;
            for(int right=n-1;right>0;right-=2)
            {
                if(right==6) right--;
                for(int j=0;j<n;j++)
                {
                    int y=up?n-1-j:j;
                    for(int x=right;x>=right-1;x--)
                    {
                        if(reserved[x,y]) continue;
                        bool bit=index<800 && (words[index/8] & (128>>(index%8)))!=0;
                        cells[x,y]=bit ^ ((x+y)%2==0);
                        index++;
                    }
                }
                up=!up;
            }
            const int border=4, side=n+2*border;
            var colors=new Color32[side*side];
            for(int y=0;y<side;y++)
                for(int x=0;x<side;x++)
                {
                    bool dark=x>=border && x<n+border && y>=border && y<n+border && cells[x-border,y-border];
                    colors[(side-1-y)*side+x]=dark?new Color32(4,18,23,255):new Color32(255,255,255,255);
                }
            var texture=new Texture2D(side,side,TextureFormat.RGB24,false) { filterMode=FilterMode.Point, wrapMode=TextureWrapMode.Clamp };
            texture.SetPixels32(colors); texture.Apply();
            return texture;
        }

        private static int Multiply(int a,int b)
        {
            int result=0;
            while(b!=0) { if((b&1)!=0) result^=a; b>>=1; a<<=1; if((a&256)!=0) a^=0x11d; }
            return result;
        }
    }
}
