using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal static class Shot
{
    private static void FireClick(object target,string field)
    {
        var control=typeof(SettingsForm).GetField(field,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(target) as Control;
        var method=typeof(Control).GetMethod("OnClick",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        method.Invoke(control,new object[]{EventArgs.Empty});
    }

    [STAThread]
    private static void Main(string[] args)
    {
        string output=args[0];
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        var screen=Screen.AllScreens.FirstOrDefault(s=>!s.Primary)??Screen.PrimaryScreen;
        foreach(string theme in new[]{"Light","Dark"})
        {
            var options=new AppSettings{MonitorId=screen.DeviceName,Theme=theme,Accent="Apple",MetricIds=MetricCatalog.DefaultLiteIds()};
            options.BarFont="Segoe UI";options.BarFontSize=13.5f;
            options.Thresholds["CPU.Load"]=new MetricThreshold{Warn=30,Crit=40};
            options.Thresholds["GPU.Load"]=new MetricThreshold{Warn=50,Crit=90};
            var metrics=MetricCatalog.LiteItems().Select(m=>{var c=m.Copy();c.Value=m.Id=="CPU.Load"?42:m.Id=="GPU.Load"?61:42;return c;}).ToArray();
            using(var form=new SettingsForm(screen,options,metrics,"Synthetic",delegate(AppSettings s){},delegate{},new ContextMenuStrip(),s=>"预计 1 行 · 合成预览"))
            {
                form.Show();form.UpdatePermission("PawnIO 设备可访问（管理员会话）");Application.DoEvents();
                var select=typeof(SettingsForm).GetMethod("SelectPage",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                select.Invoke(form,new object[]{1});Application.DoEvents();
                FireClick(form,"groupDown");Application.DoEvents();
                using(var b2=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(b2,new Rectangle(Point.Empty,form.Size));b2.Save(Path.Combine(output,"bar-"+theme.ToLowerInvariant()+".png"),ImageFormat.Png);}
                // 淡入中途：切页后立刻抓一张，验证 PagePanel 的 mid-fade 渲染不抛异常。
                select.Invoke(form,new object[]{2});Application.DoEvents();
                using(var b3=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(b3,new Rectangle(Point.Empty,form.Size));b3.Save(Path.Combine(output,"fade-"+theme.ToLowerInvariant()+".png"),ImageFormat.Png);}
                select.Invoke(form,new object[]{3});Application.DoEvents();
                using(var bmp=new Bitmap(form.Width,form.Height))
                {
                    form.DrawToBitmap(bmp,new Rectangle(Point.Empty,form.Size));
                    bmp.Save(Path.Combine(output,"threshold-"+theme.ToLowerInvariant()+".png"),ImageFormat.Png);
                }
                Console.WriteLine("threshold shot "+theme+" "+DateTime.Now.ToString("HH:mm:ss.fff"));
            }
        }
        Console.WriteLine("done");
    }
}
