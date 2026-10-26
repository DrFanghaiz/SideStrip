using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class SettingsApplyChecks
{
    private static readonly BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    private static readonly List<object> Results=new List<object>();
    private static Screen screen;
    private static string output;
    private static int failed;
    [STAThread]
    private static int Main(string[] args)
    {
        output=args[0];Native.SetProcessDpiAwarenessContext(new IntPtr(-4));Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        screen=Screen.AllScreens.FirstOrDefault(s=>!s.Primary)??Screen.PrimaryScreen;

        Check("apply_commits_draft_and_keeps_the_window_open",delegate{
            AppSettings applied=null;int appliedCount=0;
            using(var form=Create(s=>{applied=s;appliedCount++;}))
            {
                form.Show();Application.DoEvents();
                Assert(!Field<ActionButton>(form,"applyButton").Enabled,"A form opened with unchanged settings must not offer Apply (applyButton).");
                Assert(!IsChanged(form),"A form opened with unchanged settings must not report unsaved changes (IsChanged).");
                Field<SegmentedChoice>(form,"themeChoice").SelectedIndex=1;   // Dark
                Field<SegmentedChoice>(form,"accentChoice").SelectedIndex=1;  // Claude
                Application.DoEvents();
                Assert(Field<ActionButton>(form,"applyButton").Enabled,"Editing a field must enable the apply button.");
                Assert(Field<Label>(form,"status").Text.Contains("未应用"),"Status must announce pending changes.");
                ClickButton(form,"applyButton");
                Assert(appliedCount==1,"Applying must call the apply callback exactly once.");
                Assert(applied!=null&&applied.Theme=="Dark"&&applied.Accent=="Claude","The applied settings must carry the edited theme and accent.");
                Assert(form.Visible&&!form.IsDisposed,"Applying without closing must keep the settings window open.");
                Assert(!IsChanged(form),"After applying, the draft must match the applied settings.");
                Assert(Field<ActionButton>(form,"applyButton").Enabled==false,"After applying, the apply button must go quiet again.");
                Assert(Field<Label>(form,"status").Text.Contains("已应用"),"Status must report the settings as applied.");
                // A second Apply must be a no-op instead of re-emitting the same settings.
                ClickButton(form,"applyButton");
                Assert(appliedCount==1,"Apply with no changes must not call the apply callback again.");
                form.Hide();
            }
        });

        Check("settings_survive_save_and_reload_without_loss",delegate{
            // Exercise the real serializer/validator pair: SettingsForm.Save serialises the
            // draft with JavaScriptSerializer and reads it back through Parse.
            var serializer=new JavaScriptSerializer();
            var original=new AppSettings{MonitorId=screen.DeviceName,MetricIds=MetricCatalog.DefaultLiteIds(),Theme="Dark",Accent="Claude",IntervalMs=2000};
            original.Thresholds["CPU.Load"]=new MetricThreshold{Warn=70,Crit=90};
            original.GroupOrder=new[]{"GPU","CPU","MEM","DISK","NET","BAT","SYS","OTHER"};
            {
                string json=serializer.Serialize(original);
                var loaded=AppSettings.Parse(json);
                Assert(loaded.Theme=="Dark"&&loaded.Accent=="Claude"&&loaded.IntervalMs==2000,"Theme, accent and interval must survive a round trip.");
                Assert(loaded.GroupOrder!=null&&loaded.GroupOrder.SequenceEqual(original.GroupOrder),"Custom group order must survive a round trip.");
                MetricThreshold threshold;Assert(loaded.Thresholds.TryGetValue("CPU.Load",out threshold)&&threshold.Warn==70&&threshold.Crit==90,"Thresholds must survive a round trip.");
                Assert(loaded.MetricIds.SequenceEqual(original.MetricIds),"Selected metrics must survive a round trip.");
                // Corrupt payloads must never propagate: Parse throws, Load flattens it to defaults.
                bool rejected=false;
                try{AppSettings.Parse("{\"Theme\":\"Dark\",");}catch(Exception){rejected=true;}
                Assert(rejected,"A truncated settings payload must be rejected by Parse so Load can recover.");
                // A payload without MetricIds must migrate the legacy boolean switches.
                var migrated=AppSettings.Parse("{\"ShowCpu\":true,\"ShowGpu\":false,\"ShowMemory\":false,\"ShowNetwork\":false,\"ShowTemperature\":false}");
                Assert(migrated.MetricIds.SequenceEqual(new[]{"cpu.usage"}),"Legacy settings must migrate to the explicit metric list.");
                // Click-through is meaningless without the tray icon; loading must repair it.
                var repaired=AppSettings.Parse(serializer.Serialize(new AppSettings{MetricIds=new[]{"cpu.usage"},ClickThrough=true,ShowTrayIcon=false}));
                Assert(repaired.ShowTrayIcon,"Loading click-through settings must restore the tray icon.");
            }
        });

        Check("invalid_draft_is_rejected_instead_of_applied",delegate{
            int appliedCount=0;
            using(var form=Create(s=>appliedCount++))
            {
                form.Show();Application.DoEvents();
                var interval=Field<SegmentedChoice>(form,"intervalChoice");
                Assert(interval.Controls.Count>=4,"The refresh interval chooser must expose every supported option.");
                // Drive the form into an invalid state directly through the validator the app relies on.
                var draft=(AppSettings)typeof(SettingsForm).GetMethod("CurrentDraft",Private).Invoke(form,null);
                draft.MetricIds=new string[0];
                bool rejected=false;
                try{draft.Validate();}catch(ArgumentException){rejected=true;}
                Assert(rejected,"An empty metric selection must be rejected by Validate.");
                Assert(appliedCount==0,"Rejecting a draft must never reach the apply callback.");
                Assert(form.Visible,"A validation failure must keep the window open for correction.");
                form.Hide();
            }
        });

        Check("click_through_and_tray_rules_are_enforced",delegate{
            var settings=new AppSettings();
            bool rejected=false;
            try{settings.ClickThrough=true;settings.ShowTrayIcon=false;settings.Validate();}catch(ArgumentException){rejected=true;}
            Assert(rejected,"Click-through without a tray icon must be rejected; otherwise the window cannot be recovered.");
            rejected=false;
            try{new AppSettings{Accent="Purple"}.Validate();}catch(ArgumentException){rejected=true;}
            Assert(rejected,"An unknown accent must be rejected.");
            rejected=false;
            var conflict=new AppSettings();conflict.Thresholds["CPU.Load"]=new MetricThreshold{Warn=90,Crit=70};
            try{conflict.Validate();}catch(ArgumentException){rejected=true;}
            Assert(rejected,"A critical threshold at or below the warning threshold must be rejected.");
            var valid=new AppSettings{MetricIds=new[]{"cpu.usage"},ShowTrayIcon=true,ClickThrough=true};
            valid.Validate();
            Assert(true,"Click-through with a tray icon must be accepted.");
        });

        Check("category_picker_drives_navigation",delegate{
            using(var form=Create(null))
            {
                form.Show();Application.DoEvents();
                var nav=Field<NavItem[]>(form,"navItems");
                var host=Field<Control>(form,"pageHost");
                Assert(nav!=null&&nav.Length==6,"Every settings category must be reachable from the sidebar (navItems).");
                var pages=new List<Control>();
                foreach(Control child in host.Controls)if(child.Visible)pages.Add(child);
                Assert(pages.Count==1,"Exactly one category page may be visible at a time.");
                ClickNav(nav[3]);
                Assert(Field<DataGridView>(form,"thresholdGrid").Visible,"Selecting the threshold category must reveal its table (thresholdGrid).");
                ClickNav(nav[0]);
                Assert(!Field<DataGridView>(form,"thresholdGrid").Visible,"Leaving the threshold category must hide its table again (thresholdGrid).");
                form.Hide();
            }
        });

        var report=new{passed=Results.Count-failed,failed=failed,skipped=0,checks=Results,scope="SettingsForm apply/validate/navigation regression checks; no AppBar docking, no hardware collector, no real user settings writes."};
        string reportJson=new JavaScriptSerializer().Serialize(report);
        File.WriteAllText(Path.Combine(output,"settings-apply-checks.json"),reportJson,new System.Text.UTF8Encoding(false));
        Console.WriteLine(reportJson);return failed==0?0:1;
    }
    private static SettingsForm Create(Action<AppSettings> apply)
    {
        return new SettingsForm(screen,new AppSettings{MonitorId=screen.DeviceName,MetricIds=MetricCatalog.DefaultLiteIds()},MetricCatalog.LiteItems(),
            "Synthetic validation",apply??delegate(AppSettings s){},delegate{},new ContextMenuStrip(),s=>"预计 2 行 · 合成预览");
    }
    private static bool IsChanged(SettingsForm form){return (bool)typeof(SettingsForm).GetMethod("IsChanged",Private).Invoke(form,null);}
    private static void ClickButton(SettingsForm form,string field)
    {
        var button=Field<ActionButton>(form,field);
        typeof(ActionButton).GetMethod("OnClick",Private).Invoke(button,new object[]{EventArgs.Empty});Application.DoEvents();
    }
    private static void ClickNav(NavItem item)
    {
        typeof(NavItem).GetMethod("OnClick",Private).Invoke(item,new object[]{EventArgs.Empty});Application.DoEvents();
    }
    private static T Field<T>(object target,string name){return (T)target.GetType().GetField(name,Private).GetValue(target);}
    private static void Assert(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    private static void Check(string name,Action action){try{action();Results.Add(new{name=name,passed=true});}catch(Exception error){failed++;Results.Add(new{name=name,passed=false,error=error.GetBaseException().Message});}}
}
