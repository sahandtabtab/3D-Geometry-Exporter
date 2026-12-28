using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;

namespace GeometryExporter
{
    // Coordinates in the display list are page units, independent of the
    // window, monitor DPI and raster resolution. One list drives all outputs.
    internal sealed class Figure
    {
        internal const int Planes=0, Hidden=1, Axes=2, Front=3, Lines=4, Rim=5, Points=6;
        private static readonly string[] Layers = { "planes","hidden_arcs","axes","front_arcs","lines","silhouette","points" };
        private sealed class Shape
        {
            internal int Layer, Owner;
            internal string Id, Color, Path;
            internal double Radius, Stroke, Dash, Opacity;
            internal Point Position;
            internal Geometry Geometry;
        }

        private readonly List<Shape> shapes = new List<Shape>();
        private readonly HashSet<string> ids = new HashSet<string>(Layers.Select(s=>"layer_"+s));
        private readonly Scene scene;
        internal Figure(Scene scene) { this.scene = scene.Clone(); }

        private Shape Add(Item item,int layer,string id)
        {
            string slug = Regex.Replace(id,@"[^A-Za-z0-9_\.-]+","_");
            if (!Char.IsLetter(slug[0]) && slug[0]!='_') slug = "obj_"+slug;
            string key=slug;
            for (int n=2; !ids.Add(key); n++) key=slug+"_"+n;
            var s = new Shape { Layer=layer, Owner=item.Id, Id=key, Color=item.Ink=="" ? scene.Color : item.Ink };
            shapes.Add(s);
            return s;
        }

        internal void Path(Item i,int layer,string name,string data,bool hidden=false,double fill=0)
        {
            if (hidden && scene.Hidden==2) return;
            var s=Add(i,layer,name);
            s.Path=data;
            s.Geometry=Geometry.Parse(data);
            s.Geometry.Freeze();
            s.Opacity=fill;
            if (fill==0)
            {
                s.Stroke=i.Width;
                if ((hidden && scene.Hidden==0) || i.Dashed) s.Dash=scene.Dash;
            }
        }
        internal void Circle(Item i,int layer,string name,Point center,double radius,bool dot)
        {
            var s=Add(i,layer,name);
            s.Radius=radius; s.Position=center;
            s.Geometry=new EllipseGeometry(center,radius,radius);
            s.Geometry.Freeze();
            if (dot) s.Opacity=1;
            else { s.Stroke=i.Width; if (i.Dashed) s.Dash=scene.Dash; }
        }

        internal void Label(Item item,string id,string text,Point anchor)
        {
            // Outline labels once so the SVG never requires an installed font.
            var type=new Typeface(new FontFamily("Cambria"),FontStyles.Italic,FontWeights.Normal,FontStretches.Normal);
            var formatted=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,type,20,Brushes.Black,1.0);
            var glyphs=formatted.BuildGeometry(new Point());
            var r=glyphs.Bounds;
            if (r.IsEmpty) return;
            double ratio=Math.Min(1,(Scene.Page-8)/Math.Max(r.Width,r.Height));
            double x=Math.Max(4,Math.Min(Scene.Page-r.Width*ratio-4,anchor.X-r.Width*ratio/2));
            double y=Math.Max(4,Math.Min(Scene.Page-r.Height*ratio-4,anchor.Y-r.Height*ratio/2));
            var placed=glyphs.Clone();
            placed.Transform=new MatrixTransform(ratio,0,0,ratio,x-r.Left*ratio,y-r.Top*ratio);
            var group=new GeometryGroup();
            group.Children.Add(placed);
            var path=PathGeometry.CreateFromGeometry(group);
            string data=path.ToString(CultureInfo.InvariantCulture);
            if (data.StartsWith("F1") || data.StartsWith("F0")) data=data.Substring(2).TrimStart();
            Path(item,Points,id,data,false,1);
        }

        internal int? Pick(Point point,double radius)
        {
            // Use the exported geometry for picking. Decorative fills do
            // not intercept clicks on strokes or on the empty page.
            foreach (var s in shapes.OrderBy(p=>p.Layer).Reverse())
            {
                if (s.Opacity>0 && s.Opacity<1) continue;
                if (s.Opacity==1 && s.Geometry.FillContains(point)) return s.Owner;
                if (s.Geometry.StrokeContains(new Pen(Brushes.Black,s.Stroke+2*radius),point)) return s.Owner;
            }
            return null;
        }

        internal DrawingImage Preview(bool darkPaper)
        {
            var group = new DrawingGroup();
            var brushes = new Dictionary<string,Brush>();
            var rect=new Rect(0,0,Scene.Page,Scene.Page);
            using (var dc=group.Open())
            {
                // Keep the transparent page margin even on a sparse diagram.
                dc.DrawRectangle(Brushes.Transparent,null,rect);
                foreach (var s in shapes.OrderBy(p=>p.Layer))
                {
                    var color=s.Color;
                    if (darkPaper && (color=="#111111" || color=="#000000")) color="#F6F4E9";
                    if (!brushes.ContainsKey(color)) brushes[color]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
                    var brush=brushes[color];
                    Pen pen=null;
                    if (s.Stroke>0)
                    {
                        pen=new Pen(brush,s.Stroke) {StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,
                            DashCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
                        if (s.Dash>0) pen.DashStyle=new DashStyle(new[]{s.Dash/s.Stroke,s.Dash/s.Stroke},0);
                    }
                    if (s.Opacity>0 && s.Opacity<1) dc.PushOpacity(s.Opacity);
                    dc.DrawGeometry(s.Opacity>0 ? brush : null,pen,s.Geometry);
                    if (s.Opacity>0 && s.Opacity<1) dc.Pop();
                }
            }
            group.Freeze();
            return new DrawingImage(group);
        }

        internal string Svg(bool clipboard=false)
        {
            XNamespace ns="http://www.w3.org/2000/svg", ink="http://www.inkscape.org/namespaces/inkscape";
            string length=Units.Number(scene.Pixels);
            var svg=new XElement(ns+"svg",new XAttribute(XNamespace.Xmlns+"inkscape",ink),
                new XAttribute("width",length),new XAttribute("height",length),new XAttribute("viewBox","0 0 700 700"));
            XElement parent=svg;
            if (clipboard)
            {
                // Paste in Inkscape unwraps the outer envelope. Retain a
                // single selectable group carrying the scene inside it.
                parent=new XElement(ns+"g",new XAttribute("id","geometry_exporter"));
                // Inkscape pastes the objects without the root viewBox.
                // Put physical scaling on the surviving group and use an
                // identity viewBox so other SVG clients scale it only once.
                svg.SetAttributeValue("viewBox","0 0 "+length+" "+length);
                if (scene.Pixels!=Scene.Page)
                    parent.SetAttributeValue("transform","scale("+Units.Number(scene.Pixels/Scene.Page)+")");
                svg.Add(new XElement(ns+"g",parent));
            }
            parent.SetAttributeValue(Scene.Attribute,scene.Metadata());
            foreach (var layer in shapes.OrderBy(s=>s.Layer).GroupBy(s=>s.Layer))
            {
                string name=Layers[layer.Key];
                var group=new XElement(ns+"g",new XAttribute("id","layer_"+name),new XAttribute(ink+"label",name));
                if (!clipboard) group.SetAttributeValue(ink+"groupmode","layer");
                foreach (var s in layer)
                {
                    var el=new XElement(ns+(s.Path==null ? "circle" : "path"),new XAttribute("id",s.Id));
                    if (s.Path==null)
                    {
                        el.SetAttributeValue("cx",Units.Number(s.Position.X)); el.SetAttributeValue("cy",Units.Number(s.Position.Y));
                        el.SetAttributeValue("r",Units.Number(s.Radius));
                    }
                    else el.SetAttributeValue("d",s.Path);
                    el.SetAttributeValue("fill",s.Opacity>0 ? s.Color : "none");
                    if (s.Opacity>0 && s.Opacity<1) el.SetAttributeValue("fill-opacity",s.Opacity);
                    if (s.Stroke>0)
                    {
                        el.SetAttributeValue("stroke",s.Color); el.SetAttributeValue("stroke-width",s.Stroke);
                        el.SetAttributeValue("stroke-linecap","round"); el.SetAttributeValue("stroke-linejoin","round");
                        if (s.Dash>0) el.SetAttributeValue("stroke-dasharray",Units.Number(s.Dash)+","+Units.Number(s.Dash));
                    }
                    group.Add(el);
                }
                parent.Add(group);
            }
            return svg.ToString(clipboard ? SaveOptions.DisableFormatting : SaveOptions.None);
        }
    }
}
