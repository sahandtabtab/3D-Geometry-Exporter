using V = System.Windows.Media.Media3D.Vector3D;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace GeometryExporter
{
    internal static class Units
    {
        internal static readonly string[] Names = { "mm", "cm", "pt", "px", "in", "pc" };
        internal static double Factor(string name)
        {
            switch (name)
            {
                case "mm": return 96 / 25.4;
                case "cm": return 96 / 2.54;
                case "pt": return 96 / 72.0;
                case "px": return 1;
                case "in": return 96;
                case "pc": return 16;
                default: throw new ArgumentException("Unknown unit.");
            }
        }
        internal static string Number(double v)
        {
            return v.ToString("0.#########", CultureInfo.InvariantCulture);
        }
    }

    internal enum Kind { Sphere, Axes, Circle, Arc, Point, Segment, Vector, Plane }

    // World coordinates are independent of the page size. Circles and arcs
    // belong to a sphere and use local coordinates for their cutting plane.
    internal sealed class Item
    {
        internal Kind Type;
        internal int Id, Host;
        internal string Name, Ink = "";
        internal bool Visible = true, Dashed, Spherical, Fill, Overlay, Labels, Arrows;
        internal bool X = true, Y = true, Z = true, Marks = true, Center = true;
        internal double Width = 1.55, Size = 1, Start, Sweep = 90;
        internal V A, B;
        internal Item Clone() { return (Item)MemberwiseClone(); }
        internal bool Section { get { return Type == Kind.Circle || Type == Kind.Arc; } }

        internal static Item Make(Kind kind, int id, double radius)
        {
            var o = new Item { Type = kind, Id = id, Name = kind.ToString(), Host = 0 };
            switch (kind)
            {
                case Kind.Sphere:
                    o.Size = id == 0 ? 1 : radius * .55;
                    o.Width = 2.35;
                    if (id != 0) o.A = new V(0, radius * 1.45, 0);
                    break;
                case Kind.Axes: o.Size = 1.18; o.Width = 1.35; break;
                case Kind.Circle: case Kind.Arc: o.A = new V(1,1,1); break;
                case Kind.Point:
                    o.A = new V(radius,55,25); o.Spherical = true; o.Width = 4;
                    break;
                case Kind.Segment:
                    o.A = new V(-.5,.3,0)*radius;
                    o.B = new V(.4,.6,.7)*radius;
                    break;
                case Kind.Vector: o.B = new V(.35,.75,.65)*radius; o.Width = 2.1; o.Overlay=true; break;
                case Kind.Plane: o.A = new V(0,0,1); o.Size = 1.1*radius; o.Fill = true; break;
            }
            return o;
        }

        internal XElement Xml()
        {
            return new XElement("item", new XAttribute("type",Type), new XAttribute("id",Id), new XAttribute("name",Name),
                new XAttribute("host",Host),new XAttribute("color",Ink),new XAttribute("visible",Visible),
                new XAttribute("labels",Labels),new XAttribute("arrows",Arrows),
                new XAttribute("dashed",Dashed),new XAttribute("fill",Fill),new XAttribute("spherical",Spherical),new XAttribute("overlay",Overlay),
                new XAttribute("x",X),new XAttribute("y",Y),new XAttribute("z",Z),new XAttribute("marks",Marks),
                new XAttribute("center",Center),new XAttribute("width",Width),new XAttribute("size",Size),
                new XAttribute("start",Start),new XAttribute("sweep",Sweep),
                new XAttribute("a",A.ToString(CultureInfo.InvariantCulture)),new XAttribute("b",B.ToString(CultureInfo.InvariantCulture)));
        }
        internal static Item Read(XElement e)
        {
            return new Item {
                Type=(Kind)Enum.Parse(typeof(Kind),(string)e.Attribute("type")), Id=(int)e.Attribute("id"),
                Name=(string)e.Attribute("name"), Host=(int)e.Attribute("host"), Ink=(string)e.Attribute("color"),
                Visible=(bool)e.Attribute("visible"), Dashed=(bool)e.Attribute("dashed"), Fill=(bool)e.Attribute("fill"),
                Spherical=(bool)e.Attribute("spherical"), X=(bool)e.Attribute("x"), Y=(bool)e.Attribute("y"), Z=(bool)e.Attribute("z"),
                Overlay=(bool?)e.Attribute("overlay") ?? false,
                Labels=(bool?)e.Attribute("labels") ?? false, Arrows=(bool?)e.Attribute("arrows") ?? false,
                Marks=(bool)e.Attribute("marks"), Center=(bool)e.Attribute("center"), Width=(double)e.Attribute("width"),
                Size=(double)e.Attribute("size"), Start=(double)e.Attribute("start"), Sweep=(double)e.Attribute("sweep"),
                A=V.Parse((string)e.Attribute("a")), B=V.Parse((string)e.Attribute("b")) };
        }
    }

    internal sealed class Scene
    {
        internal const double Page = 700;
        internal const string Attribute = "data-3d-geometry-exporter";
        internal double Theta = 65, Phi = 45, Distance = 4, Pixels = Page;
        internal bool Perspective;
        internal string Color = "#111111", Unit = "px";
        internal int Hidden; // 0 dashed, 1 solid, 2 omitted
        internal double Dash = 3.5;
        internal List<Item> Items = new List<Item>();
        internal Item Main { get { return Items[0]; } }

        internal Scene Clone()
        {
            var copy = (Scene)MemberwiseClone();
            copy.Items = Items.Select(i=>i.Clone()).ToList();
            return copy;
        }

        internal static Scene Create(bool example = false)
        {
            var s = new Scene();
            s.Items.Add(Item.Make(Kind.Sphere,0,1));
            s.Items.Add(Item.Make(Kind.Axes,1,1));
            var normals = new[] { new V(0,0,1), new V(0,1,0), new V(1,0,0) };
            for (int k=0; k<3; ++k)
            {
                var c = Item.Make(Kind.Circle,k+2,1);
                c.Name = new[] {"XY circle","XZ circle","YZ circle"}[k];
                c.A = normals[k];
                c.Width = 1.35;
                s.Items.Add(c);
            }
            if (example)
            {
                var c = Item.Make(Kind.Circle,5,1);
                c.Name = "C1"; c.A = new V(0,1,0); c.B = new V(-.5,Math.Sqrt(3)/2,0);
                var p = Item.Make(Kind.Point,6,1);
                p.Name = "P1"; p.A = new V(1,90,120);
                s.Items.Add(c); s.Items.Add(p);
            }
            return s;
        }

        internal static bool ValidColor(string text)
        {
            return Regex.IsMatch(text ?? "", @"\A#[0-9A-Fa-f]{6}\z");
        }
        private static bool ValidVector(V p)
        {
            return Math.Abs(p.X)<=1e6 && Math.Abs(p.Y)<=1e6 && Math.Abs(p.Z)<=1e6;
        }
        internal void Validate()
        {
            if (Items.Count<1 || Items.Count>128 || Main.Type!=Kind.Sphere || Main.Id!=0 || Main.A.Length!=0 ||
                Items.Select(o=>o.Id).Distinct().Count()!=Items.Count)
                throw new InvalidDataException("Use one central sphere and up to 127 other objects.");
            if (!ValidColor(Color) || !Units.Names.Contains(Unit) || !(Pixels>=1 && Pixels<=20000))
                throw new InvalidDataException("Choose a page size from 1 to 20,000 px and a valid color.");
            if (!(Theta>=0 && Theta<=180 && Math.Abs(Phi)<=36000)) throw new ArgumentException("Use θ from 0° to 180° and φ within ±36,000°.");
            if (!(Distance>=1.1 && Distance<=100)) throw new ArgumentException("Camera distance must be 1.1 to 100 radii.");
            if (Hidden<0 || Hidden>2 || !(Dash>=.1 && Dash<=100)) throw new ArgumentException("Use a dash length from 0.1 to 100.");
            foreach (var o in Items)
            {
                if (!Enum.IsDefined(typeof(Kind),o.Type) || o.Id<0 || o.Id>10000000 || String.IsNullOrWhiteSpace(o.Name) ||
                    o.Name.Length>60 || (o.Ink!="" && !ValidColor(o.Ink))) throw new ArgumentException("Check the object name and color.");
                if (!ValidVector(o.A) || !ValidVector(o.B)) throw new ArgumentException("Coordinates must be within ±1,000,000.");
                if (!(o.Width>=.05 && o.Width<=50)) throw new ArgumentException("Use a stroke or marker size from 0.05 to 50.");
                if (!(o.Size>=.001 && o.Size<=100000)) throw new ArgumentException("Use a size from 0.001 to 100,000.");
                if (o.Type==Kind.Axes && !(o.Size>1 && o.Size<=20)) throw new ArgumentException("Axis extent must be above 1 and at most 20.");
                if (o.Section || o.Type==Kind.Plane)
                {
                    if (o.A.Length<1e-10) throw new ArgumentException("The plane normal cannot be zero.");
                    if (o.Section)
                    {
                        var host = Items.FirstOrDefault(t=>t.Id==o.Host && t.Type==Kind.Sphere);
                        if (host==null) throw new ArgumentException("Choose an existing sphere for this circle.");
                        if (Math.Abs(V.DotProduct(o.A/o.A.Length,o.B))>=host.Size)
                            throw new ArgumentException(o.Name + " needs a plane that cuts through its sphere.");
                    }
                }
                if (!(Math.Abs(o.Start)<=36000 && Math.Abs(o.Sweep)<=360 && Math.Abs(o.Sweep)>.0001))
                    throw new ArgumentException("Use a nonzero sweep within ±360°.");
                if ((o.Type==Kind.Vector || o.Type==Kind.Segment) && (o.A-o.B).Length<1e-10)
                    throw new ArgumentException("Enter two different endpoints.");
                if (o.Type==Kind.Point && o.Spherical && o.A.X<0) throw new ArgumentException("Point radius cannot be negative.");
            }
        }

        internal XElement Xml()
        {
            return new XElement("scene",new XAttribute("version",1),new XAttribute("theta",Theta),new XAttribute("phi",Phi),
                new XAttribute("distance",Distance),new XAttribute("perspective",Perspective),new XAttribute("px",Pixels),
                new XAttribute("unit",Unit),new XAttribute("color",Color),new XAttribute("hidden",Hidden),new XAttribute("dash",Dash),
                Items.Select(i=>i.Xml()));
        }
        internal static Scene Read(XElement e)
        {
            if (e==null || e.Name!="scene" || (int?)e.Attribute("version")!=1 || e.Elements().Take(129).Count()>128)
                throw new InvalidDataException("Unsupported 3D Geometry Exporter scene.");
            var scene = new Scene {Theta=(double)e.Attribute("theta"),Phi=(double)e.Attribute("phi"),Distance=(double)e.Attribute("distance"),
                Perspective=(bool)e.Attribute("perspective"),Pixels=(double)e.Attribute("px"),Unit=(string)e.Attribute("unit"),
                Color=(string)e.Attribute("color"),Hidden=(int)e.Attribute("hidden"),Dash=(double)e.Attribute("dash"),
                Items=e.Elements("item").Select(Item.Read).ToList()};
            scene.Validate();
            return scene;
        }
        internal static XElement Parse(string text)
        {
            using (var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 16000000 }))
                return XElement.Load(reader);
        }
        internal string Metadata()
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(Xml().ToString(SaveOptions.DisableFormatting)));
        }
        internal static Scene FromSvg(string svg)
        {
            var data=Parse(svg).DescendantsAndSelf().Attributes()
                .Where(a=>a.Name==Attribute || a.Name=="data-sphere-plotter").Take(2).ToArray();
            if (data.Length!=1) throw new InvalidDataException(data.Length==0 ? "No 3D Geometry Exporter scene in this SVG." : "Copy one diagram at a time.");
            return Read(Parse(Encoding.UTF8.GetString(Convert.FromBase64String(data[0].Value))));
        }
    }

    internal sealed class Preferences
    {
        internal bool Dark, Pinned, Minimize, DarkPaper;
        internal int Dpi = 300;
        internal Scene Current = Scene.Create();
        internal readonly List<Scene> Recent = new List<Scene>();
        internal readonly SortedDictionary<string, Scene> Presets =
            new SortedDictionary<string, Scene>(StringComparer.OrdinalIgnoreCase);

        internal void Remember(Scene item)
        {
            string key = item.Metadata();
            Recent.RemoveAll(x => x.Metadata() == key);
            Recent.Insert(0, item.Clone());
            if (Recent.Count > 30) Recent.RemoveAt(30);
        }

        // Read the previous application's settings on first launch only.
        // The editor always writes to its own settings file.
        internal static Preferences LoadPortable(string file)
        {
            if (file==null) return new Preferences();
            if (File.Exists(file)) return Load(file);
            return Load(Path.Combine(Path.GetDirectoryName(file),"SpherePlotter.settings.xml"));
        }

        internal static Preferences Load(string file)
        {
            if (!File.Exists(file)) return new Preferences();
            XElement doc = Scene.Parse(File.ReadAllText(file));
            var state = new Preferences {
                Dpi = (int?)doc.Attribute("dpi") ?? 300,
                Dark = (bool?)doc.Attribute("dark") ?? false,
                DarkPaper = (bool?)doc.Attribute("paper") ?? false,
                Pinned = (bool?)doc.Attribute("pin") ?? false,
                Minimize = (bool?)doc.Attribute("minimize") ?? false,
                Current = Scene.Read(doc.Element("scene"))
            };
            if (state.Dpi < 1 || state.Dpi > 9600) state.Dpi = 300;
            foreach (var el in doc.Elements("preset")) state.Presets[(string)el.Attribute("name")] = Scene.Read(el.Element("scene"));
            foreach (var el in doc.Elements("recent").Elements("scene").Take(30)) state.Recent.Add(Scene.Read(el));
            return state;
        }
        internal void Save(string file)
        {
            var doc = new XElement("settings", new XAttribute("dark", Dark), new XAttribute("pin", Pinned),
                new XAttribute("dpi", Dpi),
                new XAttribute("paper", DarkPaper), new XAttribute("minimize", Minimize), Current.Xml(),
                new XElement("recent", Recent.Select(x => x.Xml())),
                Presets.Select(x => new XElement("preset", new XAttribute("name", x.Key), x.Value.Xml())));
            string tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            doc.Save(tmp);
            if (File.Exists(file)) File.Replace(tmp, file, null);
            else File.Move(tmp, file);
        }
    }
}
