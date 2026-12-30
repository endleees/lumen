using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
class MakeIcon
{
    static byte[] Frame(int size) {
        using (var bitmap=new Bitmap(size,size,PixelFormat.Format32bppArgb))
        using (var g=Graphics.FromImage(bitmap))
        using (var stream=new MemoryStream()) {
            g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(size/128f,size/128f);
            var p=new GraphicsPath();
            p.AddArc(3,3,56,56,180,90);p.AddArc(69,3,56,56,270,90);p.AddArc(69,69,56,56,0,90);p.AddArc(3,69,56,56,90,90);p.CloseFigure();
            using(var gradient=new LinearGradientBrush(new Point(18,0),new Point(98,126),Color.FromArgb(37,56,75),Color.FromArgb(17,26,34)))
                g.FillPath(gradient,p);
            if(size>24)g.DrawPath(new Pen(Color.FromArgb(145,76,194,255),2),p);
            var star=new GraphicsPath();
            star.AddBezier(62,17,68,49,76,57,109,64);star.AddBezier(109,64,76,70,68,79,62,111);
            star.AddBezier(62,111,55,79,48,70,15,64);star.AddBezier(15,64,48,57,55,49,62,17);
            g.FillPath(new SolidBrush(Color.FromArgb(76,194,255)),star);
            if(size>=24)g.FillEllipse(new SolidBrush(Color.FromArgb(180,240,255)),90,23,11,11);
            bitmap.Save(stream,ImageFormat.Png);return stream.ToArray();
        }
    }
    static void Main(){
        int[] sizes={16,20,24,32,40,48,64,128,256};
        using(var bw=new BinaryWriter(File.Create("Lumen.ico"))){
            var frames=Array.ConvertAll(sizes,Frame);
            bw.Write((short)0);bw.Write((short)1);bw.Write((short)sizes.Length);
            int next=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++){
                bw.Write((byte)sizes[i]);bw.Write((byte)sizes[i]);bw.Write((short)0);bw.Write((short)1);bw.Write((short)32);
                bw.Write(frames[i].Length);bw.Write(next);next+=frames[i].Length;
            }
            foreach(var frame in frames)bw.Write(frame);
        }
    }
}
