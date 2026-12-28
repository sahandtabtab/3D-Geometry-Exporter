using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Shapes;
using V=System.Windows.Media.Media3D.Vector3D;

namespace GeometryExporter
{
    internal sealed partial class Editor
    {
        private static readonly string[] AddNames={"Great circle","Offset circle","Arc","Point","Line segment","Vector","Plane","Sphere","Axes"};
        private static readonly Kind[] AddKinds={Kind.Circle,Kind.Circle,Kind.Arc,Kind.Point,Kind.Segment,Kind.Vector,Kind.Plane,Kind.Sphere,Kind.Axes};

        private void ObjectControls()
        {
            var add=Get<ComboBox>("Add");
            add.ItemsSource=AddNames;
            add.SelectionChanged+=delegate {
                int pos=add.SelectedIndex;
                if (pos<0 || updating) return;
                add.SelectedIndex=-1;
                Change(delegate { AddItem(pos,null); });
            };
            Click("Duplicate",()=>Change(()=>AddItem(-1,Selected)));
            Click("Delete",()=>Change(delegate {
                var i=Selected;
                if (i.Id==0) return;
                if (S.Items.Any(t=>t.Section && t.Host==i.Id)) throw new ArgumentException("Remove this sphere’s circles and arcs first.");
                S.Items.Remove(i); selectedId=0;
            }));
        }
        private void AddItem(int pos,Item original)
        {
            int id=S.Items.Max(i=>i.Id)+1;
            var obj=original==null ? Item.Make(AddKinds[pos],id,S.Main.Size) : original.Clone();
            obj.Id=id; obj.Visible=true;
            string name=original==null ? AddNames[pos] : original.Name;
            if (original!=null && obj.Type==Kind.Sphere) obj.A+=Camera.Y*obj.Size*.75;
            Get<ScrollViewer>("ObjectScroll").ScrollToEnd();
            if (original==null && obj.Section)
            {
                if (Selected.Type==Kind.Sphere) obj.Host=selectedId;
                else if (Selected.Section) obj.Host=Selected.Host;
                if (pos==1)
                {
                    obj.A=Camera.Z;
                    obj.B=Camera.Z*(.5*S.Items.First(i=>i.Id==obj.Host).Size);
                }
            }
            if (name.Length>54) name=name.Substring(0,54);
            obj.Name=name;
            for (int j=2;S.Items.Any(i=>i.Name==obj.Name);j++) obj.Name=name+" "+j;
            S.Items.Add(obj);
            selectedId=id;
            Get<ScrollViewer>("DetailScroll").ScrollToTop();
        }

        private TextBlock Caption(string text)
        {
            var label=new TextBlock { Text=text,Margin=new Thickness(0,0,0,4) };
            label.SetResourceReference(FrameworkElement.StyleProperty,"Caption");
            return label;
        }
        private Button Small(string label,string tip,Action clicked)
        {
            var btn=new Button { Content=label,ToolTip=tip,FontSize=12,Padding=new Thickness(6,2,6,2),MinHeight=27 };
            btn.Click+=delegate { clicked(); };
            return btn;
        }
        private static string Icon(Kind kind)
        {
            switch (kind)
            {
                case Kind.Sphere: return "M2,10 A8,8 0 1 1 18,10 8,8 0 1 1 2,10 M2,10 A8,3.4 0 1 0 18,10 8,3.4 0 1 0 2,10";
                case Kind.Axes: return "M2,14 L18,6 M2,6 L18,14 M10,1 V19";
                case Kind.Circle: return "M3,14 A8,4 -30 1 1 17,6 8,4 -30 1 1 3,14Z";
                case Kind.Arc: return "M2,15 A12,12 0 0 1 17,4";
                case Kind.Plane: return "M1,14 L6,5 H19 L14,14Z";
                case Kind.Segment: return "M3,16 L17,4 M2,15 L4,17 M16,3 L18,5";
                case Kind.Vector: return "M3,17 L17,3 M10,3 H17 V10";
                default: return "M6,10 A4,4 0 1 1 14,10 4,4 0 1 1 6,10Z";
            }
        }
        private void RenderList()
        {
            var rows=Get<StackPanel>("Objects");
            rows.Children.Clear();
            foreach (var item in S.Items)
            {
                var i=item;
                bool active=i.Id==selectedId;
                var row=new DockPanel { Height=33 };
                var frame=new Border { CornerRadius=new CornerRadius(5),Child=row };
                if (active) frame.SetResourceReference(Border.BackgroundProperty,"Hover");
                var eye=Small("",(i.Visible ? "Hide " : "Show ")+i.Name,()=>Change(delegate { i.Visible=!i.Visible; }));
                AutomationProperties.SetName(eye,(i.Visible ? "Hide " : "Show ")+i.Name);
                eye.Content=new Path { Data=Geometry.Parse("M1,10 Q10,-2 19,10 Q10,22 1,10Z M7.5,10 A2.5,2.5 0 1 1 12.5,10 2.5,2.5 0 1 1 7.5,10"+
                    (i.Visible ? "" : " M3,3 L17,17")) };
                eye.SetResourceReference(Control.ForegroundProperty,"Muted");
                if (!i.Visible) eye.Opacity=.6;
                DockPanel.SetDock(eye,Dock.Right);
                row.Children.Add(eye);
                var pick=Small("",i.Name+"   ·   "+i.Type,delegate {
                    if (selectedId==i.Id) return;
                    selectedId=i.Id;
                    BindSelection();
                });
                pick.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                var content=new DockPanel();
                var icon=new Path { Data=Geometry.Parse(Icon(i.Type)),Margin=new Thickness(2,0,10,0) };
                if (i.Type==Kind.Point) icon.SetResourceReference(Shape.FillProperty,active ? "Accent" : "Muted");
                content.Children.Add(icon);
                if (i.Ink!="")
                {
                    var chip=new Ellipse { Width=10,Height=10,Fill=Paint(i.Ink),Margin=new Thickness(6,0,2,0) };
                    DockPanel.SetDock(chip,Dock.Right); content.Children.Add(chip);
                }
                var title=new TextBlock { Text=i.Name,FontSize=13,VerticalAlignment=VerticalAlignment.Center,
                    TextTrimming=TextTrimming.CharacterEllipsis,FontWeight=active ? FontWeights.SemiBold : FontWeights.Normal };
                content.Children.Add(title);
                pick.Content=content;
                AutomationProperties.SetName(pick,i.Name);
                if (active) pick.SetResourceReference(Control.ForegroundProperty,"Accent");
                if (!i.Visible) pick.Opacity=.5;
                row.Children.Add(pick);
                rows.Children.Add(frame);
                if (active)
                {
                    activeName=title;
                    frame.Loaded+=delegate { frame.BringIntoView(); };
                }
            }
        }
        private TextBlock activeName;
        private void BindSelection()
        {
            if (current==null) Revert();
            else { updating=true; try { RenderList(); Details(); } finally { updating=false; } }
            Get<ScrollViewer>("DetailScroll").ScrollToTop();
        }

        private Grid Row(params FrameworkElement[] fields)
        {
            var grid=new Grid { Margin=new Thickness(0,0,0,7) };
            for (int k=0;k<fields.Length;k++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                var wrap=new Border { Child=fields[k], Margin=new Thickness(k==0 ? 0 : 4,0,k==fields.Length-1 ? 0 : 4,0) };
                Grid.SetColumn(wrap,k); grid.Children.Add(wrap);
            }
            return grid;
        }
        private StackPanel Field(string title,Control input)
        {
            var panel=new StackPanel();
            var cap=Caption(title); panel.Children.Add(cap);
            AutomationProperties.SetLabeledBy(input,cap);
            input.MinHeight=30; input.Height=30;
            panel.Children.Add(input);
            return panel;
        }
        private TextBox Input(string value,string title)
        {
            var box=new TextBox {Text=value,FontSize=13,MaxLength=18,Padding=new Thickness(8,3,8,3),ToolTip=title};
            AutomationProperties.SetName(box,title);
            return box;
        }
        private StackPanel Numeric(string caption,double value,Action<double> set,double step=.1,string tip=null)
        {
            var box=Input(F(value),tip ?? caption);
            Edit(box,()=>set(Number(box)),step);
            return Field(caption,box);
        }
        private CheckBox Toggle(string title,bool value,Action<bool> set)
        {
            var check=new CheckBox {Content=title,IsChecked=value,FontSize=13,Margin=new Thickness(0,0,13,0)};
            check.Click+=delegate { bool flag=check.IsChecked==true; Change(()=>set(flag)); };
            return check;
        }
        private ComboBox Choices(string[] labels,int selection,Action<int> set)
        {
            var combo=new ComboBox {ItemsSource=labels,SelectedIndex=selection,FontSize=13};
            combo.SelectionChanged+=delegate {
                if (updating || combo.SelectedIndex<0) return;
                int k=combo.SelectedIndex; Change(()=>set(k));
            };
            return combo;
        }
        private StackPanel Inline(params FrameworkElement[] controls)
        {
            var row=new StackPanel { Orientation=Orientation.Horizontal,Margin=new Thickness(0,4,0,10) };
            foreach (var c in controls) row.Children.Add(c);
            return row;
        }
        private Grid Coords(string title,V value,Action<V> set,bool spherical=false)
        {
            V v=value;
            return Row(Numeric(title+(spherical ? " R" : " X"),v.X,n=>{v.X=n; set(v);}),
                Numeric(spherical ? "θ (°)" : "Y",v.Y,n=>{v.Y=n; set(v);},spherical?1:.1,title+" "+(spherical ? "θ" : "Y")),
                Numeric(spherical ? "φ (°)" : "Z",v.Z,n=>{v.Z=n; set(v);},spherical?1:.1,title+" "+(spherical ? "φ" : "Z")));
        }

        private Button InkButton(Item i)
        {
            var button=Small("","Choose a color for just this object",()=>PickColor(i.Ink=="" ? S.Color : i.Ink,
                c=>Change(delegate { i.Ink=c; })));
            button.SetResourceReference(Control.BackgroundProperty,"Panel");
            button.SetResourceReference(Control.BorderBrushProperty,"Line");
            button.Content=InlineInk(i);
            button.HorizontalContentAlignment=HorizontalAlignment.Left;
            return button;
        }
        private Border inherited;
        private StackPanel InlineInk(Item i)
        {
            var panel=new StackPanel { Orientation=Orientation.Horizontal };
            var chip=new Border {Width=16,Height=16,CornerRadius=new CornerRadius(3),Background=Paint(i.Ink=="" ? S.Color : i.Ink),
                Margin=new Thickness(2,0,8,0),BorderThickness=new Thickness(1),BorderBrush=Paint("#66808080")};
            if (i.Ink=="") inherited=chip;
            panel.Children.Add(chip);
            panel.Children.Add(new TextBlock {Text=i.Ink=="" ? "Default" : i.Ink,VerticalAlignment=VerticalAlignment.Center});
            return panel;
        }
        private void Details()
        {
            var i=Selected;
            var root=Get<StackPanel>("Details");
            var cells=root.Children;
            cells.Clear();
            inherited=null;
            Get<TextBlock>("DetailsTitle").Text=i.Type==Kind.Segment ? "LINE SEGMENT" : i.Type.ToString().ToUpperInvariant();
            Btn("Delete").IsEnabled=i.Id!=0;
            Btn("Delete").ToolTip=i.Id==0 ? "Hide the central sphere using the eye icon" : "Delete selected object";
            var name=Input(i.Name,"Object name"); name.MaxLength=60;
            Edit(name,delegate {
                if (String.IsNullOrWhiteSpace(name.Text)) throw new ArgumentException("Give this object a name.");
                i.Name=name.Text; activeName.Text=i.Name;
            });
            var width=Numeric(i.Type==Kind.Point ? "MARKER RADIUS" : "STROKE",i.Width,v=>i.Width=v,.1,
                "Size in diagram units on the 700-unit page");
            FrameworkElement second=width;
            if (i.Type==Kind.Sphere) second=Numeric("RADIUS",i.Size,v=>i.Size=v);
            if (i.Type==Kind.Axes) second=Numeric("EXTENT",i.Size,v=>i.Size=v,.05,"Projected length in sphere radii");
            if (i.Type==Kind.Plane) second=Numeric("HALF WIDTH",i.Size,v=>i.Size=v);
            if (i.Type==Kind.Point)
                second=Field("COORDINATES",Choices(new[]{"Cartesian","Spherical"},i.Spherical ? 1 : 0,k=>{
                    if (k==0) i.A=Camera.Location(i);
                    else
                    {
                        var p=i.A;
                        i.A=p.Length==0 ? new V() : new V(p.Length,Math.Acos(p.Z/p.Length)/Camera.Deg,Math.Atan2(p.Y,p.X)/Camera.Deg);
                    }
                    i.Spherical=k==1;
                }));
            cells.Add(Row(Field("NAME",name),second));
            if (i.Type==Kind.Sphere && i.Id!=0) cells.Add(Coords("CENTER",i.A,v=>i.A=v));
            if (i.Section || i.Type==Kind.Plane)
            {
                var spheres=S.Items.Where(s=>s.Type==Kind.Sphere).ToList();
                if (i.Section && spheres.Count>1) cells.Add(Row(Field("SPHERE",Choices(spheres.Select(s=>s.Name).ToArray(),
                    spheres.FindIndex(t=>t.Id==i.Host),k=>i.Host=spheres[k].Id))));
                cells.Add(Coords("NORMAL",i.A,v=>i.A=v));
                cells.Add(Coords(i.Section ? "POINT" : "CENTER",i.B,v=>i.B=v));
                var shortcuts=Inline(Small("XY","Set plane normal to +Z",()=>Change(()=>i.A=Camera.Z)),
                    Small("XZ","Set plane normal to +Y",()=>Change(()=>i.A=Camera.Y)),
                    Small("YZ","Set plane normal to +X",()=>Change(()=>i.A=Camera.X)),
                    Small(i.Section ? "Through center" : "At origin","Set plane point to (0, 0, 0)",()=>Change(()=>i.B=new V())));
                shortcuts.Margin=new Thickness(0,-4,0,5); cells.Add(shortcuts);
                if (i.Type==Kind.Arc)
                    cells.Add(Row(Numeric("START (°)",i.Start,v=>i.Start=v,1),Numeric("SWEEP (°)",i.Sweep,v=>i.Sweep=v,1)));
            }
            if (i.Type==Kind.Point) cells.Add(Coords("POINT",i.A,v=>i.A=v,i.Spherical));
            if (i.Type==Kind.Segment || i.Type==Kind.Vector)
            {
                cells.Add(Coords("FROM",i.A,v=>i.A=v));
                cells.Add(Coords("TO",i.B,v=>i.B=v));
            }
            if (i.Type==Kind.Axes)
            {
                cells.Add(Inline(Toggle("X",i.X,v=>i.X=v),Toggle("Y",i.Y,v=>i.Y=v),Toggle("Z",i.Z,v=>i.Z=v)));
                cells.Add(Inline(Toggle("Origin",i.Center,v=>i.Center=v),Toggle("Surface markers",i.Marks,v=>i.Marks=v)));
                cells.Add(Inline(Toggle("Arrowheads",i.Arrows,v=>i.Arrows=v),Toggle("Axis labels",i.Labels,v=>i.Labels=v)));
            }
            var paint=new DockPanel();
            var caption=Caption("COLOR"); DockPanel.SetDock(caption,Dock.Top); paint.Children.Add(caption);
            if (i.Ink!="")
            {
                var clear=Small("×","Use the default color",()=>Change(()=>i.Ink=""));
                clear.Width=24; clear.FontSize=16; clear.Padding=new Thickness(1);
                DockPanel.SetDock(clear,Dock.Right); paint.Children.Add(clear);
            }
            var swatch=InkButton(i); swatch.Height=30;
            paint.Children.Add(swatch);
            var dash=Toggle("Dashed",i.Dashed,v=>i.Dashed=v);
            if (second!=width) cells.Add(Row(width,paint));
            else cells.Add(Row(paint,dash));
            if (i.Type==Kind.Sphere || i.Type==Kind.Plane)
                cells.Add(Inline(dash,Toggle("Light fill",i.Fill,v=>i.Fill=v)));
            if (i.Type==Kind.Axes) cells.Add(Inline(dash));
            if (i.Type==Kind.Point) cells.Add(Inline(Toggle("Show name beside point",i.Labels,v=>i.Labels=v)));
            if (i.Type==Kind.Vector || i.Type==Kind.Segment)
                cells.Add(Inline(Toggle("Always visible through spheres",i.Overlay,v=>i.Overlay=v)));
        }
    }
}
