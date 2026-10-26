using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

internal static class Shot
{
    private static readonly BindingFlags P=BindingFlags.Instance|BindingFlags.NonPublic;
    private static Screen screen;
    [STAThread]
    private static void Main(string[] args)
    {
        string output=args[0];
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        screen=Screen.AllScreens.FirstOrDefault(s=>!s.Primary)??Screen.PrimaryScreen;
        string[] pages={"main","bar","metrics","thresholds","hardware","about"};
        foreach(string theme in new[]{"Light","Dark"})
        foreach(string page in pages)
        {
            var options=new AppSettings{MonitorId=screen.DeviceName,Theme=theme,Accent="Apple",MetricIds=MetricCatalog.DefaultLiteIds()};
            using(var form=Make(options))
            {
                form.Show();
                form.UpdatePermission("PawnIO 设备可访问（管理员会话）");
                var select=typeof(SettingsForm).GetMethod("SelectPage",P);
                int index=Array.IndexOf(pages,page);
                select.Invoke(form,new object[]{index});
                if(form.GetType().GetField("thresholdsTab",P)==null) { }
                Application.DoEvents();
                using(var bmp=new Bitmap(form.Width,form.Height))
                {
                    form.DrawToBitmap(bmp,new Rectangle(Point.Empty,form.Size));
                    bmp.Save(Path.Combine(output,"page-"+page+"-"+theme.ToLowerInvariant()+".png"),ImageFormat.Png);
                }
                form.Hide();
            }
        }
        Console.WriteLine("done");
    }
    private static SettingsForm Make(AppSettings options)
    {
        var metrics=MetricCatalog.LiteItems().Select(m=>{var c=m.Copy();c.Value=42;return c;}).ToArray();
        return new SettingsForm(screen,options,metrics,"Synthetic",delegate(AppSettings s){},delegate{},new ContextMenuStrip(),s=>"预计 2 行 · 合成预览");
    }
}
