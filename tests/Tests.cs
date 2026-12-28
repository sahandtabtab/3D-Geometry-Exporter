using System;
using System.Linq;
using System.Xml.Linq;
using System.IO;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using V = System.Windows.Media.Media3D.Vector3D;

namespace GeometryExporter
{
    internal static partial class Tests
    {
        private static void Check(bool ok,string description)
        {
            if (!ok) throw new Exception(description);
        }
        private static void Match(Scene s,string file)
        {
            var actual=Renderer.Draw(s).Svg();
            File.WriteAllText("build/"+file,actual);
            var sample=XElement.Load(file);
            var doc=XElement.Parse(actual);
            var shapes=doc.Descendants().ToDictionary(x=>(string)x.Attribute("id"));
            Check(sample.Descendants().Count()==shapes.Count,"Different shape count");
            Check(sample.Elements().Select(e=>(string)e.Attribute("id")).SequenceEqual(doc.Elements().Select(e=>(string)e.Attribute("id"))),"Layer ordering");
            foreach (var expected in sample.Descendants())
            {
                string id=(string)expected.Attribute("id");
                var item=shapes[id];
                Check(item.Name==expected.Name && (string)item.Parent.Attribute("id")== (string)expected.Parent.Attribute("id"),id+" layer");
                foreach (var attr in expected.Attributes())
                {
                    string value=(string)item.Attribute(attr.Name);
                    if (attr.Name=="cx" || attr.Name=="cy" || attr.Name=="r")
                        Check(Math.Abs((double)attr-(double)item.Attribute(attr.Name))<.000051,id+" center/radius");
                    else if (attr.Value=="#111") Check(value=="#111111",id+" ink");
                    else Check(attr.Value==value,id+" "+attr.Name+" "+attr.Value+" vs "+value);
                }
            }
            Check(Scene.FromSvg(actual).Metadata()==s.Metadata(),"SVG round trip");
            Check(actual.Contains("data-3d-geometry-exporter="),"Current SVG attribute");
            Check(Scene.FromSvg(actual.Replace(Scene.Attribute,"data-sphere-plotter")).Metadata()==s.Metadata(),
                "Reopen previous SVG format");
            Console.WriteLine("PASS   "+file+"    "+(shapes.Count-5)+" shapes, paths and layers");
        }

        internal static void Rendering()
        {
            var a=Scene.Create(); a.Phi=-45;
            Match(a,"simple_sphere.svg");
            var s=Scene.Create(true);
            Match(s,"sphere_diagram.svg");
            var f=Renderer.Draw(s);
            Check(f.Pick(new System.Windows.Point(616.2,380.1446),3)==6,"Pick example point");
            Check(f.Pick(new System.Windows.Point(0,0),3)==null,"Empty page");
            Check(f.Pick(new System.Windows.Point(350,350),3)==1,"Pick axes origin");
            Check(f.Preview(false).Width==700 && f.Preview(true).Height==700,"Page bounds");
            string original=f.Svg();
            f.Preview(true);
            Check(f.Svg()==original,"Preview contrast must not alter export");
            var clip=XElement.Parse(f.Svg(true));
            var inner=clip.Elements().Single().Elements().Single();
            Check(inner.Elements().Count()==5 && inner.Attribute(Scene.Attribute)!=null,"Paste envelope");
            Check(Scene.FromSvg(f.Svg(true)).Metadata()==s.Metadata(),"Paste metadata");
            var half=s.Clone(); half.Pixels=350;
            var small=XElement.Parse(Renderer.Draw(half).Svg(true));
            Check((string)small.Attribute("viewBox")=="0 0 350 350" &&
                (string)small.Elements().Single().Elements().Single().Attribute("transform")=="scale(0.5)",
                "Clipboard physical scale survives removal of root viewBox");
            var labels=s.Clone();
            labels.Items[1].Labels=labels.Items[1].Arrows=labels.Items[6].Labels=true;
            var annotated=Renderer.Draw(labels);
            var outlines=XElement.Parse(annotated.Svg());
            var label=outlines.Descendants().Single(n=>(string)n.Attribute("id")=="label_P1");
            var bounds=Geometry.Parse((string)label.Attribute("d")).Bounds;
            Check(bounds.X>580 && bounds.Y>330 && bounds.Bottom<380,"Point label is near its marker "+bounds);
            Check(annotated.Svg().Contains("x_axis_head"),"Axis arrow");
            File.WriteAllBytes("build/labels.png",new PngImage(annotated,labels,96).Bytes);
            foreach (int dpi in new[]{96,300})
            {
                var p=new PngImage(f,s,dpi);
                var bitmap=BitmapFrame.Create(new MemoryStream(p.Bytes));
                Check(p.Width==Math.Ceiling(700*dpi/96.0) && p.Width==bitmap.PixelWidth && p.Width==bitmap.PixelHeight &&
                    Math.Abs(dpi-bitmap.DpiX)<.1,"PNG dimensions and density");
                var data=new byte[p.Width*p.Height*4];
                new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0).CopyPixels(data,p.Width*4,0);
                Check(data[3]==0 && data[(p.Width*p.Height/2+p.Width/2)*4+3]==255,"PNG alpha");
                Check(data.SequenceEqual(p.DibV5().Skip(124)),"DIB pixel match");
                if (dpi==96) File.WriteAllBytes("build/sample.png",p.Bytes);
            }
            s.Theta=Camera.Iso;
            var c=new Camera(s);
            foreach (var axis in new[]{Camera.X,Camera.Y,Camera.Z})
                Check(Math.Abs(c.Project(axis).Length-Math.Sqrt(2.0/3))<1e-8,"Isometric");
            var p1=Scene.Create();
            int id=10;
            foreach (Kind kind in Enum.GetValues(typeof(Kind))) p1.Items.Add(Item.Make(kind,id++,1));
            p1.Items.Last().Name="A & B <C>";
            foreach (var persp in new[]{false,true}) foreach (var theta in new[]{0,65,90,180})
            {
                p1.Perspective=persp;
                p1.Theta=theta;
                var svg=Renderer.Draw(p1).Svg();
                Check(!svg.Contains("NaN") && !svg.Contains("Infinity"),"Finite paths");
                Check(Scene.FromSvg(svg).Metadata()==p1.Metadata(),"All objects restored");
                if (theta==65 && persp) File.WriteAllText("build/scene.svg",svg);
            }
            var settings=new Preferences { Current=p1, Dark=true, Pinned=true, Minimize=true, Dpi=600 };
            settings.Remember(s); settings.Remember(s);
            settings.Presets["example"]=s;
            settings.Save("build/settings.xml");
            var restored=Preferences.Load("build/settings.xml");
            var migration=Directory.CreateDirectory(Path.Combine("build",Guid.NewGuid().ToString("N")));
            var legacy=Path.Combine(migration.FullName,"SpherePlotter.settings.xml");
            var target=Path.Combine(migration.FullName,"3DGeometryExporter.settings.xml");
            settings.Save(legacy);
            string previous=File.ReadAllText(legacy);
            Check(Preferences.LoadPortable(target).Current.Metadata()==p1.Metadata(),"Read previous settings");
            new Preferences().Save(target);
            Check(Preferences.LoadPortable(target).Current.Metadata()==Scene.Create().Metadata() &&
                File.ReadAllText(legacy)==previous,"New settings take precedence and preserve the previous file");
            Check(restored.Current.Metadata()==p1.Metadata() && restored.Recent.Count==1 && restored.Dark &&
                restored.Pinned && restored.Minimize && restored.Dpi==600 && restored.Presets.Count==1,"Portable settings");
            VisibilityTests();
            Console.WriteLine("PASS   SVG metadata, clipboard payloads, PNG, settings, visibility and projections");
        }
        private static void Reject(Action action)
        {
            bool rejected=false;
            try { action(); } catch (Exception) { rejected=true; }
            Check(rejected,"Invalid data was accepted");
        }
        private static void VisibilityTests()
        {
            var s=Scene.Create();
            s.Perspective=true; s.Theta=0;
            s.Items.RemoveRange(1,4);
            var c=Item.Make(Kind.Circle,1,1);
            c.Name="Latitude"; c.A=Camera.Z; c.B=.2*Camera.Z;
            s.Items.Add(c);
            // The perspective horizon is z=R²/d=0.25, not z=0.
            Check(Renderer.Draw(s).Svg().Contains("Latitude_back_1"),"Shifted horizon");
            c.B=.3*Camera.Z;
            Check(Renderer.Draw(s).Svg().Contains("Latitude_front_1"),"Near cap");
            c.B=Camera.Z;
            Reject(()=>Renderer.Draw(s));
            c.B=new V(); c.A=new V();
            Reject(()=>Renderer.Draw(s));
            s.Items.Remove(c);
            var l=Item.Make(Kind.Segment,2,1);
            l.A=new V(-2,0,-2); l.B=new V(2,0,-2);
            s.Perspective=false;
            s.Items.Add(l);
            var svg=XElement.Parse(Renderer.Draw(s).Svg());
            Check(svg.Descendants().Count(x=>x.Name.LocalName=="path")==3 &&
                svg.Descendants().Count(x=>x.Attribute("stroke-dasharray")!=null)==1,"Occluded line");
            l.Overlay=true;
            Check(!Renderer.Draw(s).Svg().Contains("stroke-dasharray"),"Always visible line");
            l.Overlay=false; s.Hidden=2;
            Check(!Renderer.Draw(s).Svg().Contains("layer_hidden_arcs"),"Hidden line omitted");
            var b=Item.Make(Kind.Sphere,3,1);
            b.A=new V(.9,0,1);
            s.Items.Add(b); s.Hidden=0;
            Check(Renderer.Draw(s).Svg().Contains("sphere_silhouette_back"),"Secondary sphere hides rim");
            b.A=new V(0,0,4);
            s.Perspective=true;
            Reject(()=>Renderer.Draw(s));
            Reject(()=>Scene.FromSvg("<svg/>"));
            Reject(()=>Scene.FromSvg("<!DOCTYPE svg><svg/>"));
            Reject(()=>PngImage.Dimensions(Renderer.Draw(Scene.Create()),s,9600));
        }
        static partial void WindowTests();

        [STAThread]
        public static int Main()
        {
            try { Rendering(); WindowTests(); return 0; }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
