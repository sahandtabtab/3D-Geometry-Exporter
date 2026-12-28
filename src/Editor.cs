using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;

[assembly: AssemblyTitle("3D Geometry Exporter")]
[assembly: AssemblyProduct("3D Geometry Exporter")]
[assembly: AssemblyDescription("Interactive vector geometry diagrams")]
[assembly: AssemblyCopyright("Copyright (c) 2026 3D Geometry Exporter contributors")]
[assembly: AssemblyVersion("0.1.1.0")]

namespace GeometryExporter
{
    internal static class Program
    {
        [STAThread]
        public static int Main()
        {
            try
            {
                var app = new Application();
                var editor = new Editor(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "3DGeometryExporter.settings.xml"));
                return app.Run(editor.Window);
            }
            catch (Exception e) { MessageBox.Show(e.GetBaseException().Message, "3D Geometry Exporter", MessageBoxButton.OK, MessageBoxImage.Error); return 1; }
        }
    }

    internal sealed partial class Editor
    {
        internal readonly Window Window;
        private readonly Preferences settings;
        private readonly string settingsFile;
        private Scene S { get { return settings.Current; } }
        private Item Selected { get { return S.Items.First(i=>i.Id==selectedId); } }
        private int selectedId;
        private Scene good;
        private Figure current;
        private readonly List<Scene> undo=new List<Scene>(), redo=new List<Scene>();
        private readonly Dictionary<TextBox,string> errors=new Dictionary<TextBox,string>();
        private TextBox typing;
        private readonly TextBox size, color, dpi, theta, phi, distance;
        private readonly ComboBox projection, units;
        private readonly Image preview;
        private readonly TextBlock placeholder;
        private bool pngMode, updating, skipSave, isOptions;
        private double zoom=1;
        private bool Overlay { get { return Get<Grid>("Overlay").Visibility==Visibility.Visible; } }
        private T Get<T>(string name) where T : class { return (T)Window.FindName(name); }
        private Button Btn(string name) { return Get<Button>(name); }
        private void Click(string name, Action task)
        {
            Btn(name).Click += delegate { try { task(); } catch (Exception e) { Report(e.GetBaseException().Message); } };
        }
        private IntPtr Handle { get { return new WindowInteropHelper(Window).Handle; } }
        private static Brush Paint(string hex) { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }

        internal Editor(string file)
        {
            settingsFile=file;
            try { settings=Preferences.LoadPortable(file); Renderer.Draw(settings.Current); }
            catch { settings=new Preferences(); skipSave=true; }
            using (var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                Window=(Window)XamlReader.Load(stream);
            var area=SystemParameters.WorkArea;
            Window.Width=Math.Min(Window.Width,area.Width);
            Window.Height=Math.Min(Window.Height,area.Height);
            Window.SizeChanged+=delegate {
                double scale=Math.Min(1,Math.Min(Window.ActualWidth/816,Window.ActualHeight/594));
                if (scale>0) ((FrameworkElement)Window.Content).LayoutTransform=new ScaleTransform(scale,scale);
            };
            size=Get<TextBox>("SizeBox"); color=Get<TextBox>("ColorBox"); dpi=Get<TextBox>("DpiBox");
            theta=Get<TextBox>("Theta"); phi=Get<TextBox>("Phi"); distance=Get<TextBox>("Distance");
            projection=Get<ComboBox>("Projection"); units=Get<ComboBox>("UnitsList");
            preview=Get<Image>("Preview"); placeholder=Get<TextBlock>("Placeholder");
            dpi.Text=settings.Dpi.ToString(CultureInfo.InvariantCulture);
            SetTheme();
            Controls();
            PanelControls();
            ObjectControls();
            Bind();
            Window.Closed+=delegate { SaveSettings(); };
            Window.Loaded+=delegate {
                if (skipSave) Report("Could not open settings. The original file will remain untouched.");
            };
        }
        private bool SaveSettings()
        {
            if (settingsFile==null || skipSave) return true;
            Scene live=S;
            try
            {
                if (good!=null) settings.Current=good;
                settings.Save(settingsFile);
                return true;
            }
            catch (Exception ex) { Report("Settings were not saved. "+ex.Message); return false; }
            finally { settings.Current=live; }
        }

        private void Controls()
        {
            Window.PreviewKeyDown += KeyDown;
            Get<Border>("Header").MouseLeftButtonDown += (s,e) => {
                if (e.ClickCount == 2)
                    Window.WindowState = Window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                else if (e.ButtonState == MouseButtonState.Pressed) Window.DragMove();
            };
            Click("Close", Window.Close);
            Click("Minimize", delegate { Window.WindowState = WindowState.Minimized; });
            Click("Pin", delegate { settings.Pinned = !settings.Pinned; SetPin(); });
            Click("Theme", delegate { settings.Dark = !settings.Dark; settings.DarkPaper = settings.Dark; SetTheme(); });
            Click("Paper", delegate { settings.DarkPaper = !settings.DarkPaper; SetPaper(); });
            Click("Undo",delegate { Undo(false); });
            Click("Redo",delegate { Undo(true); });
            Click("ColorPicker",delegate { PickColor(S.Color,c=>color.Text=c); });
            Click("Copy",delegate { Publish(false); });
            Click("Save",delegate { Publish(true); });
            Click("PngMode",delegate { SelectOutput(true); });
            Click("SvgMode",delegate { SelectOutput(false); });
            Click("Fit",delegate { zoom=1; Zoom(); });
            Click("ZoomIn",delegate { AdjustZoom(1.25); });
            Click("ZoomOut",delegate { AdjustZoom(.8); });
            var sheet=Get<Border>("Sheet");
            sheet.SizeChanged+=delegate { Zoom(); };
            sheet.PreviewMouseWheel+=(o,e)=> { AdjustZoom(e.Delta>0 ? 1.25 : .8); e.Handled=true; };
            SetupDrag(sheet);
            units.ItemsSource=Units.Names;
            units.SelectionChanged+=delegate {
                if (updating || units.SelectedItem==null) return;
                string name=(string)units.SelectedItem;
                Change(delegate { S.Unit=name; });
            };
            projection.ItemsSource=new[]{"Orthographic","Isometric","Perspective","Front (−Y)","Back (+Y)","Right (+X)","Left (−X)","Top (+Z)","Bottom (−Z)","Reset view"};
            projection.SelectionChanged+=delegate {
                if (updating || projection.SelectedIndex<0) return;
                int v=projection.SelectedIndex;
                Change(delegate {
                    S.Perspective=v==2;
                    if (v==1) { S.Theta=Camera.Iso; S.Phi=45; }
                    if (v>=3)
                    {
                        S.Theta=new[]{90.0,90,90,90,0,180,65}[v-3];
                        S.Phi=new[]{-90.0,90,0,180,0,0,45}[v-3];
                        if (v==9) S.Distance=4;
                    }
                });
            };
            Edit(theta,delegate { S.Theta=Number(theta); },1);
            Edit(phi,delegate { S.Phi=Number(phi); },1);
            Edit(distance,delegate { S.Distance=Number(distance); },.1);
            Edit(size,delegate { S.Pixels=Number(size)*Units.Factor(S.Unit); },1);
            Edit(color,delegate {
                string c="#"+color.Text.Trim().TrimStart('#').ToUpperInvariant();
                if (!Scene.ValidColor(c)) throw new ArgumentException("Use six hex digits for the color.");
                S.Color=c;
                Get<Border>("Swatch").Background=Paint(c);
                if (inherited!=null) inherited.Background=Paint(c);
            });
            dpi.TextChanged+=delegate { if (!updating && current!=null) Ready(); };
            SelectOutput(false);
        }
        private void KeyDown(object sender, KeyEventArgs e)
        {
            try
            {
                var mod=Keyboard.Modifiers;
                bool ctrl=mod==ModifierKeys.Control;
                bool combo=mod==(ModifierKeys.Control|ModifierKeys.Shift);
                if (Overlay)
                {
                    if (e.Key==Key.Escape) ClosePanel();
                    else if (e.Key==Key.Enter && Keyboard.FocusedElement==Get<TextBox>("PresetName")) SavePreset();
                    else if (e.Key==Key.Enter && (ctrl || Keyboard.FocusedElement==Get<TextBox>("DashLength"))) ApplyPanel();
                    else return;
                }
                else if (e.Key==Key.Escape) { if (current==null) Revert(); else { zoom=1; Zoom(); } }
                else if (e.Key==Key.Enter && (combo || ctrl)) Publish(false);
                else if (ctrl && e.Key==Key.S) Publish(true);
                else if (ctrl && e.Key==Key.H) OpenPanel(false);
                else if (ctrl && e.Key==Key.OemComma) OpenPanel(true);
                else if (ctrl && e.Key==Key.Z) Undo(false);
                else if ((ctrl && e.Key==Key.Y) || (combo && e.Key==Key.Z)) Undo(true);
                else if (e.Key==Key.Enter && Keyboard.FocusedElement is TextBox)
                {
                    if (current==null) { Report("Correct the highlighted value or press Esc."); }
                    else if (UpdateDimensions()) { Get<Border>("Sheet").Focus(); Bind(); }
                }
                else return;
                e.Handled=true;
            }
            catch (Exception ex) { e.Handled=true; Report(ex.Message); }
        }
        private void SetPin()
        {
            Window.Topmost = settings.Pinned;
            Btn("Pin").SetResourceReference(Control.ForegroundProperty, settings.Pinned ? "Accent" : "Ink");
            Btn("Pin").Background = settings.Pinned ? (Brush)Window.Resources["Hover"] : Brushes.Transparent;
        }

        private void SetPaper()
        {
            Get<Border>("Sheet").Background = Paint(settings.DarkPaper ? "#20262D" : "#FFFFFF");
            placeholder.Foreground = Paint(settings.DarkPaper ? "#B2B8BF" : "#6C7C88");
            Btn("Paper").ToolTip = settings.DarkPaper ? "Use white preview paper" : "Use dark preview paper";
            if (current != null) DrawPreview();
        }

        internal void SetTheme()
        {
            string[] names = { "BackgroundBrush", "Panel", "Ink", "Muted", "Line", "Accent", "OnAccent", "Hover", "Good", "Error" };
            string[] palette = settings.Dark ?
                new[] { "101214","1A1E21","F6F4E9","B2B8BF","384149","80D8F5","04131A","293339","87DFBD","FF8996" } :
                new[] { "FAF9F4","FFFEFA","172535","465965","CBD2D7","005BA3","FFFDF8","E8EFF3","157355","AB3042" };
            for (int i=0; i<names.Length; i++) Window.Resources[names[i]] = Paint("#" + palette[i]);
            Get<System.Windows.Shapes.Path>("ThemeIcon").Data = Geometry.Parse(settings.Dark ?
                "M6,10 A4,4 0 1 1 14,10 4,4 0 1 1 6,10 M10,1 V3 M10,17 V19 M1,10 H3 M17,10 H19 M3.6,3.6 L5,5 M15,15 L16.4,16.4 M3.6,16.4 L5,15 M15,5 L16.4,3.6" :
                "M17,12 A7.6,7.6 0 1 1 8,3 A7,7 0 0 0 17,12 Z");
            SetPin();
            SetPaper();
        }


        private sealed class DialogOwner : System.Windows.Forms.IWin32Window
        {
            public IntPtr Handle { get; set; }
        }
        private void PickColor(string initial,Action<string> pick)
        {
            using (var dialog=new System.Windows.Forms.ColorDialog {
                FullOpen=true, Color=System.Drawing.ColorTranslator.FromHtml(initial) })
            {
                if (dialog.ShowDialog(new DialogOwner { Handle=Handle })==System.Windows.Forms.DialogResult.OK)
                    pick(String.Format("#{0:X2}{1:X2}{2:X2}",dialog.Color.R,dialog.Color.G,dialog.Color.B));
            }
        }
        private static string F(double value) { return value.ToString("0.########",CultureInfo.InvariantCulture); }
        private static double Number(TextBox field)
        {
            double value;
            if (!Double.TryParse(field.Text.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out value)
                || Double.IsNaN(value) || Double.IsInfinity(value))
                throw new ArgumentException("Enter a number or press Esc to cancel.");
            return value;
        }

        private TextBox invalidValue;
        private void ClearInvalidValue()
        {
            if (invalidValue!=null && !errors.ContainsKey(invalidValue)) invalidValue.ClearValue(Control.BorderBrushProperty);
            invalidValue=null;
        }
        private void Edit(TextBox box,Action read,double step=0)
        {
            box.TextChanged+=delegate {
                if (updating) return;
                bool first=typing!=box;
                typing=box;
                ClearInvalidValue();
                bool parsed=false;
                try
                {
                    read();
                    parsed=true;
                    errors.Remove(box);
                    box.ClearValue(Control.BorderBrushProperty);
                    if (errors.Count!=0) { Invalid(errors.Values.First()); return; }
                    Refresh(first);
                    if (box==theta || box==phi) ViewFields(false);
                }
                catch (Exception e)
                {
                    // A geometric conflict can be resolved in a different
                    // field. Only a parse error must be fixed in this box.
                    if (!parsed) errors[box]=e.Message;
                    else invalidValue=box;
                    box.SetResourceReference(Control.BorderBrushProperty,"Error");
                    Invalid(e.Message);
                    // A valid correction must create an undo step even if
                    // this field began with a transient incomplete number.
                    if (first) typing=null;
                }
            };
            box.LostKeyboardFocus+=delegate { typing=null; };
            if (step>0)
                box.PreviewMouseWheel+=(o,e)=>{
                    if (Keyboard.Modifiers==ModifierKeys.Control ||
                        (!box.IsKeyboardFocusWithin && box!=size && box!=theta && box!=phi && box!=distance)) return;
                    double v;
                    try { v=Number(box); } catch { return; }
                    double delta=box==size && (S.Unit=="cm" || S.Unit=="in") ? .01 : step;
                    if (Keyboard.Modifiers==ModifierKeys.Shift) delta*=.1;
                    box.Text=F(v+Math.Sign(e.Delta)*delta);
                    e.Handled=true;
                };
        }
        private void ViewFields(bool replace)
        {
            bool prev=updating;
            updating=true;
            if (replace)
            {
                theta.Text=F(Math.Round(S.Theta,5)); phi.Text=F(Math.Round(S.Phi,5));
                distance.Text=S.Perspective ? F(S.Distance) : "—";
            }
            projection.SelectedIndex=S.Perspective ? 2 : Math.Abs(S.Theta-Camera.Iso)<1e-7 && S.Phi==45 ? 1 : 0;
            distance.IsEnabled=S.Perspective;
            Get<StackPanel>("DistancePanel").Opacity=S.Perspective ? 1 : .55;
            updating=prev;
        }
        private void Bind()
        {
            typing=null;
            ClearInvalidValue();
            foreach (var box in errors.Keys) box.ClearValue(Control.BorderBrushProperty);
            errors.Clear();
            if (!S.Items.Any(i=>i.Id==selectedId)) selectedId=0;
            updating=true;
            try
            {
                ViewFields(true);
                units.SelectedItem=S.Unit;
                size.Text=F(S.Pixels/Units.Factor(S.Unit));
                color.Text=S.Color;
                Get<Border>("Swatch").Background=Paint(S.Color);
                RenderList();
                Details();
            }
            finally { updating=false; }
            Refresh(false);
        }
        private void Push(List<Scene> stack,Scene s)
        {
            stack.Add(s);
            if (stack.Count>80) stack.RemoveAt(0);
        }
        private void Refresh(bool remember)
        {
            Figure f=Renderer.Draw(S);
            if (remember && good!=null) Push(undo,good);
            if (remember || typing!=null) redo.Clear();
            current=f;
            good=S.Clone();
            preview.Opacity=1;
            DrawPreview();
            Zoom();
            Btn("Undo").IsEnabled=undo.Count>0;
            Btn("Redo").IsEnabled=redo.Count>0;
            Btn("Copy").IsEnabled=Btn("Save").IsEnabled=true;
            Get<TextBlock>("AdvancedTitle").Text=S.Hidden==0 && S.Dash==3.5 ? "Advanced" : "Advanced •";
            Ready();
        }
        private void Invalid(string message)
        {
            current=null;
            preview.Opacity=.42;
            Btn("Copy").IsEnabled=Btn("Save").IsEnabled=false;
            Btn("Undo").IsEnabled=true;
            Get<TextBlock>("PngSize").Text="";
            Report(message);
        }
        private void Undo(bool forward)
        {
            if (current==null) { Revert(); return; }
            var stack=forward ? redo : undo;
            if (stack.Count==0) return;
            Push(forward ? undo : redo,good);
            settings.Current=stack.Last().Clone();
            stack.RemoveAt(stack.Count-1);
            Bind();
        }
        private void Revert()
        {
            settings.Current=good.Clone();
            Bind();
        }
        private void Change(Action edit)
        {
            if (current==null) { Revert(); Report("Incomplete changes reverted. Try again."); return; }
            int previous=selectedId;
            try
            {
                edit();
                S.Validate();
                Renderer.Draw(S);
                Push(undo,good); redo.Clear();
                Bind();
            }
            catch (Exception e) { selectedId=previous; Revert(); Report(e.Message); }
        }
        private void DrawPreview()
        {
            preview.Source=current.Preview(settings.DarkPaper);
            placeholder.Visibility=S.Items.Any(i=>i.Visible) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void SetupDrag(Border sheet)
        {
            var view=Get<ScrollViewer>("Viewport");
            Point anchor=new Point();
            double x=0,y=0;
            bool pan=false,moved=false;
            // Start an orbit before the nested ScrollViewer handles focus.
            // Leave the scrollbar buttons, thumb and track to WPF.
            sheet.PreviewMouseDown+=(o,e)=>{
                if (current==null || (e.ChangedButton!=MouseButton.Left && e.ChangedButton!=MouseButton.Right)) return;
                for (var hit=e.OriginalSource as Visual; hit!=null && hit!=sheet; hit=VisualTreeHelper.GetParent(hit) as Visual)
                    if (hit is System.Windows.Controls.Primitives.ScrollBar) return;
                sheet.Focus();
                pan=e.ChangedButton==MouseButton.Right;
                anchor=e.GetPosition(sheet); moved=false;
                x=pan ? view.HorizontalOffset : S.Phi;
                y=pan ? view.VerticalOffset : S.Theta;
                sheet.CaptureMouse(); e.Handled=true;
            };
            sheet.PreviewMouseUp+=(o,e)=>{
                if (!sheet.IsMouseCaptured) return;
                sheet.ReleaseMouseCapture(); e.Handled=true;
                if (!pan && !moved && current!=null && preview.ActualWidth>0)
                {
                    Point p=e.GetPosition(preview);
                    double factor=Scene.Page/preview.ActualWidth;
                    int? id=current.Pick(new Point(p.X*factor,p.Y*factor),factor*4);
                    if (id.HasValue && selectedId!=id.Value) { selectedId=id.Value; BindSelection(); }
                }
            };
            sheet.PreviewMouseMove+=(o,e)=>{
                if (!sheet.IsMouseCaptured) return;
                var delta=e.GetPosition(sheet)-anchor;
                if (!moved && delta.Length<1) return;
                if (pan) { view.ScrollToHorizontalOffset(x-delta.X); view.ScrollToVerticalOffset(y-delta.Y); return; }
                S.Phi=Math.Round((x-delta.X*.5)%360,2);
                S.Theta=Math.Round(Math.Max(0,Math.Min(180,y-delta.Y*.5)),2);
                try { Refresh(!moved); moved=true; ViewFields(true); }
                catch (ArgumentException ex) { S.Phi=good.Phi; S.Theta=good.Theta; Report(ex.Message); }
            };
        }
        private void AdjustZoom(double factor)
        {
            var view=Get<ScrollViewer>("Viewport");
            double x=view.ScrollableWidth==0 ? .5 : (view.HorizontalOffset+view.ViewportWidth/2)/view.ExtentWidth;
            double y=view.ScrollableHeight==0 ? .5 : (view.VerticalOffset+view.ViewportHeight/2)/view.ExtentHeight;
            zoom=Math.Max(.25,Math.Min(12,zoom*factor));
            Zoom();
            view.UpdateLayout();
            view.ScrollToHorizontalOffset(x*view.ExtentWidth-view.ViewportWidth/2);
            view.ScrollToVerticalOffset(y*view.ExtentHeight-view.ViewportHeight/2);
        }
        private void Zoom()
        {
            var sheet=Get<Border>("Sheet");
            double span=Math.Min(sheet.ActualWidth,sheet.ActualHeight)-18;
            if (span<=0) return;
            preview.Width=preview.Height=span*zoom;
            Btn("Fit").Content=Math.Abs(zoom-1)<.001 ? "Fit" : Math.Round(zoom*100)+"%";
        }

        private void Publish(bool file)
        {
            if (current==null) { Report("Finish the current edit or press Esc before exporting."); return; }
            if (!UpdateDimensions()) return;
            string path=null;
            if (file)
            {
                var dialog=new SaveFileDialog {
                    Filter=pngMode ? "PNG image|*.png" : "SVG vector image|*.svg",
                    FileName=pngMode ? "geometry.png" : "geometry.svg" };
                if (dialog.ShowDialog(Window)!=true) return;
                path=dialog.FileName;
            }
            if (pngMode)
            {
                var png=new PngImage(current,S,settings.Dpi);
                if (file) File.WriteAllBytes(path,png.Bytes);
                else DiagramClipboard.WritePng(Handle,png.Bytes,png.DibV5());
            }
            else
            {
                string svg=current.Svg(!file);
                if (file) File.WriteAllText(path,svg,new UTF8Encoding(false));
                else DiagramClipboard.Write(Handle,svg);
            }
            settings.Remember(S);
            Status((pngMode ? "PNG" : "SVG")+(file ? " saved" : " copied"),"Good");
            SaveSettings();
            if (!file && settings.Minimize) Window.WindowState=WindowState.Minimized;
        }

        private void SelectOutput(bool png)
        {
            pngMode = png;
            var selected = Btn(png ? "PngMode" : "SvgMode");
            var other = Btn(png ? "SvgMode" : "PngMode");
            selected.SetResourceReference(Control.BackgroundProperty, "Hover");
            selected.SetResourceReference(Control.ForegroundProperty, "Accent");
            other.Background = Brushes.Transparent;
            other.SetResourceReference(Control.ForegroundProperty, "Muted");
            Get<StackPanel>("PngControls").Visibility = png ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("SaveTitle").Text = png ? "Save PNG" : "Save SVG";
            Get<TextBlock>("CopyTitle").Text = png ? "Copy PNG" : "Copy to SVG";
            Btn("Save").ToolTip = png ? "Save PNG   (Ctrl+S)" : "Save SVG   (Ctrl+S)";
            Btn("Copy").ToolTip = (png ? "Copy a transparent PNG at the selected DPI" : "Copy as vector paths for Inkscape")
                + "   (Ctrl+Shift+Enter)";
            if (current != null) Ready();
        }

        private bool UpdateDimensions()
        {
            if (!pngMode) return true;
            var output = Get<TextBlock>("PngSize");
            output.Text = "";
            int value;
            if (!int.TryParse(dpi.Text, NumberStyles.None, CultureInfo.InvariantCulture, out value) || value < 1 || value > 9600)
            {
                Report("Use a DPI from 1 to 9600.");
                return false;
            }
            settings.Dpi = value;
            if (current == null) return true;
            try
            {
                var dimensions = PngImage.Dimensions(current, S, value);
                output.Text = dimensions.Width + " × " + dimensions.Height + " px";
                return true;
            }
            catch (ArgumentException e) { Report(e.Message); return false; }
        }

        private void Ready()
        {
            if (!UpdateDimensions()) return;
            Status("Ready", "Good");
        }
        private void Status(string text, string role)
        {
            var status = Get<TextBlock>("Status");
            status.Text = text;
            status.ToolTip = text;
            status.SetResourceReference(TextBlock.ForegroundProperty, role == "Error" ? role : "Muted");
            Get<System.Windows.Shapes.Ellipse>("Dot").SetResourceReference(System.Windows.Shapes.Shape.FillProperty, role);
        }
        private void Report(string message)
        {
            if (Get<Grid>("Overlay").IsVisible) Get<TextBlock>("PanelNote").Text = message;
            else Status(message, "Error");
        }
    }
}
