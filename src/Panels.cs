using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GeometryExporter
{
    internal sealed partial class Editor
    {
        private void PanelControls()
        {
            Click("Advanced",delegate { OpenPanel(true); });
            Click("Library",delegate { OpenPanel(false); });
            Click("Dismiss",ClosePanel);
            Click("Apply",ApplyPanel);
            Get<ComboBox>("HiddenStyle").ItemsSource=new[]{"Dashed","Solid","Hide"};
            Click("ReadClip",delegate { Restore(DiagramClipboard.Read(Handle)); });
            Click("ReadSvg",delegate {
                var dialog=new OpenFileDialog {Filter="SVG vector image|*.svg"};
                if (dialog.ShowDialog(Window)!=true) return;
                if (new FileInfo(dialog.FileName).Length>16000000) throw new InvalidDataException("Use an SVG under 16 MB.");
                Restore(Scene.FromSvg(File.ReadAllText(dialog.FileName)));
            });
            Click("SavePreset",SavePreset);
            Click("New",()=>Restore(Scene.Create()));
            Click("OffsetExample",()=>Restore(Scene.Create(true)));
            Click("Two",delegate {
                var scene=Scene.Create();
                scene.Items[1].Visible=false;
                var ball=Item.Make(Kind.Sphere,5,1);
                ball.A=Camera.Y*1.55; ball.Name="Sphere 2"; ball.Size=.82; ball.Ink="#1479BA";
                scene.Items.Add(ball);
                var circle=scene.Items[2].Clone();
                circle.Id=6; circle.Host=5; circle.Name="Equator"; circle.Ink=ball.Ink;
                scene.Items.Add(circle);
                Restore(scene);
            });
            Click("Credits",delegate {
                using (var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("LICENSE.txt")))
                using (var upstream=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Latex-Exporter.txt")))
                {
                    new Window {Title="About 3D Geometry Exporter",Width=544,Height=432,Owner=Window,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                        Content=new TextBox { Text="3D Geometry Exporter  ·  0.1.1  ·  Windows x64\n\n"+reader.ReadToEnd()+"\n\nAdapted code from LaTeX Exporter\n\n"+upstream.ReadToEnd(),
                            IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Background=Window.Background,Foreground=Window.Foreground,
                            Padding=new Thickness(18),FontSize=14,VerticalScrollBarVisibility=ScrollBarVisibility.Auto }
                    }.ShowDialog();
                }
            });
        }

        private void OpenPanel(bool options)
        {
            if (current==null) { Report("Finish the current edit or press Esc to revert it."); return; }
            isOptions=options;
            Get<TextBlock>("PanelTitle").Text=options ? "Advanced" : "History & presets";
            Get<TextBlock>("PanelNote").Text=options ? "Changes apply to the current diagram." : "Select a scene to reopen it. Ctrl+Z restores the previous one.";
            Btn("Apply").Content=options ? "Apply" : "Done";
            Get<StackPanel>("Options").Visibility=options ? Visibility.Visible : Visibility.Collapsed;
            Get<StackPanel>("HistoryPanel").Visibility=options ? Visibility.Collapsed : Visibility.Visible;
            Get<Grid>("Overlay").Visibility=Visibility.Visible;
            Get<ScrollViewer>("PanelScroll").ScrollToTop();
            if (options)
            {
                Get<ComboBox>("HiddenStyle").SelectedIndex=S.Hidden;
                Get<TextBox>("DashLength").Text=F(S.Dash);
                Get<CheckBox>("Keep").IsChecked=settings.Pinned;
                Get<CheckBox>("AfterCopy").IsChecked=settings.Minimize;
                Get<ComboBox>("HiddenStyle").Focus();
            }
            else { RefreshLists(); Get<TextBox>("PresetName").Focus(); }
        }
        private void ClosePanel()
        {
            Get<Grid>("Overlay").Visibility=Visibility.Collapsed;
            Get<Border>("Sheet").Focus();
        }
        private void ApplyPanel()
        {
            if (isOptions)
            {
                double dash=Number(Get<TextBox>("DashLength"));
                if (!(dash>=.1 && dash<=100)) throw new ArgumentException("Use a dash length from 0.1 to 100.");
                int mode=Get<ComboBox>("HiddenStyle").SelectedIndex;
                if (S.Hidden!=mode || S.Dash!=dash) Change(delegate { S.Hidden=mode; S.Dash=dash; });
                settings.Pinned=Get<CheckBox>("Keep").IsChecked==true;
                settings.Minimize=Get<CheckBox>("AfterCopy").IsChecked==true;
                SetPin(); SaveSettings();
            }
            ClosePanel();
        }
        private void Restore(Scene scene)
        {
            Renderer.Draw(scene);
            ClosePanel();
            zoom=1;
            Change(delegate { settings.Current=scene.Clone(); selectedId=0; });
        }
        private void SavePreset()
        {
            string name=Get<TextBox>("PresetName").Text.Trim();
            if (name.Length==0) { Report("Name your preset first."); return; }
            if (settings.Presets.ContainsKey(name) &&
                MessageBox.Show(Window,"Replace the existing preset?","Save scene",MessageBoxButton.YesNo)!=MessageBoxResult.Yes) return;
            settings.Presets[name]=S.Clone();
            Get<TextBox>("PresetName").Clear();
            RefreshLists(); SaveSettings();
        }
        private void RefreshLists()
        {
            var presets=Get<StackPanel>("Presets");
            var history=Get<StackPanel>("Recents");
            presets.Children.Clear(); history.Children.Clear();
            foreach (var pair in settings.Presets)
                AddListItem(presets,pair.Key,pair.Value,()=>Restore(pair.Value),()=>settings.Presets.Remove(pair.Key));
            foreach (var item in settings.Recent)
            {
                string title=String.Join(", ",item.Items.Where(i=>i.Visible).Select(i=>i.Name));
                AddListItem(history,title.Length==0 ? "Hidden objects" : title,item,()=>Restore(item),()=>settings.Recent.Remove(item));
            }
            if (history.Children.Count==0)
                history.Children.Add(new TextBlock { Text="Copied and saved diagrams will appear here.", Margin=new Thickness(0,4,0,4), Opacity=.7 });
        }

        private void AddListItem(Panel target, string title, Scene item, Action load, Action remove)
        {
            var row = new DockPanel();
            var delete = new Button { Content = "×", ToolTip = "Remove", FontSize = 19, Width = 34 };
            delete.Click += delegate { remove(); RefreshLists(); SaveSettings(); };
            DockPanel.SetDock(delete, Dock.Right);
            row.Children.Add(delete);
            var info = new StackPanel();
            info.Children.Add(new TextBlock { Text = title.Replace("\r", "").Replace("\n", " "), FontSize = 14,
                FontFamily = new FontFamily("Consolas"), TextTrimming = TextTrimming.CharacterEllipsis });
            info.Children.Add(new TextBlock { Text = (item.Perspective ? "Perspective" : "Orthographic")+"   ·   θ "+F(item.Theta)+"°   ·   φ "+F(item.Phi)+"°   ·   "+F(item.Pixels/Units.Factor(item.Unit))+" "+item.Unit,
                Opacity = .72, FontSize = 12 });
            var button = new Button { Content = info, HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = title };
            button.Click += delegate { try { load(); } catch (Exception ex) { Report(ex.Message); } };
            row.Children.Add(button);
            target.Children.Add(row);
        }
    }
}
