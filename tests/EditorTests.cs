using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GeometryExporter
{
    internal static partial class Tests
    {
        private static void Capture(Editor editor,string name,int width=968,int height=752)
        {
            var root=(FrameworkElement)editor.Window.Content;
            root.Measure(new Size(width,height));
            root.Arrange(new Rect(0,0,width,height));
            root.UpdateLayout();
            var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bmp.Render(root);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using (var file=File.Create("build/"+name+".png")) encoder.Save(file);
        }
        private static void Click(Window w,string id)
        {
            ((Button)w.FindName(id)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        static partial void WindowTests()
        {
            var editor=new Editor(null);
            var w=editor.Window;
            Check(w.Title=="3D Geometry Exporter","Application title");
            var resources=typeof(Editor).Assembly.GetManifestResourceNames();
            Check(Array.IndexOf(resources,"LICENSE.txt")>=0 && Array.IndexOf(resources,"Latex-Exporter.txt")>=0,"Both MIT notices");
            Func<string,TextBox> field=n=>(TextBox)w.FindName(n);
            Func<string,ComboBox> menu=n=>(ComboBox)w.FindName(n);
            Func<string> status=()=>((TextBlock)w.FindName("Status")).Text;
            Capture(editor,"light");
            Check(status()=="Ready","Window initialization");
            Click(w,"Pin"); Check(w.Topmost,"Topmost pin");
            Click(w,"Theme"); Capture(editor,"dark");
            Click(w,"Paper"); Check(((Border)w.FindName("Sheet")).Background.ToString()=="#FFFFFFFF","Paper");
            Click(w,"Theme");
            foreach (var unit in Units.Names) menu("UnitsList").SelectedItem=unit;
            menu("UnitsList").SelectedItem="px";
            Check(field("SizeBox").Text=="700","Unit conversion drift");
            menu("Projection").SelectedIndex=1;
            Check(field("Theta").Text.StartsWith("54.7356"),"Isometric");
            menu("Projection").SelectedIndex=2;
            Check(field("Distance").IsEnabled,"Perspective distance");
            Click(w,"PngMode");
            field("DpiBox").Text="300";
            Click(w,"ZoomIn");
            Check(((TextBlock)w.FindName("PngSize")).Text=="2188 × 2188 px","PNG independent of preview zoom");
            Click(w,"Fit");
            menu("Add").SelectedIndex=1;
            Check(((StackPanel)w.FindName("Objects")).Children.Count==6,"Add circle "+status());
            Capture(editor,"perspective");
            Capture(editor,"small",816,594);
            Click(w,"Duplicate");
            Check(((StackPanel)w.FindName("Objects")).Children.Count==7,"Duplicate");
            Click(w,"Delete");
            Click(w,"Undo");
            Check(((StackPanel)w.FindName("Objects")).Children.Count==7,"Undo delete");
            Click(w,"Redo");
            Check(((StackPanel)w.FindName("Objects")).Children.Count==6,"Redo delete");
            Click(w,"Advanced");
            Capture(editor,"advanced");
            ((CheckBox)w.FindName("AfterCopy")).IsChecked=true;
            menu("HiddenStyle").SelectedIndex=2;
            Click(w,"Apply");
            Click(w,"Library");
            field("PresetName").Text="Custom view"; Click(w,"SavePreset");
            Capture(editor,"history");
            Click(w,"OffsetExample");
            Click(w,"SvgMode");
            Capture(editor,"offset-circle");
            Check(((StackPanel)w.FindName("Objects")).Children.Count==7,"Offset circle scene");
            field("Phi").Text="-";
            Check(!((Button)w.FindName("Copy")).IsEnabled,"No stale copy");
            field("Phi").Text="-30";
            Check(status()=="Ready" && ((Button)w.FindName("Copy")).IsEnabled,"Corrected input");
            Click(w,"Library"); Click(w,"Two");
            Capture(editor,"two-spheres");
            Click(w,"Undo");
            foreach (int pos in new[]{0,2,3,4,5,6,7,8})
            {
                menu("Add").SelectedIndex=pos;
                Check(status()=="Ready","Add "+pos+" "+status());
                Capture(editor,"item-"+pos);
                Click(w,"Undo");
            }
            w.Close();
            Console.WriteLine("PASS   Editor, controls, history, PNG mode, undo and validation");
        }
    }
}
