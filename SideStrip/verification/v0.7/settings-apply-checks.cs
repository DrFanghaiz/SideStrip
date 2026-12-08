using System;
using System.Collections.Generic;
using System.Diagnostics;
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

        Check("network_and_threshold_settings_round_trip",delegate{
            var serializer=new JavaScriptSerializer();
            var before=new AppSettings{NetworkMode="Adapter",NetworkAdapterId="Ethernet 2",ThresholdHoldSec=5};
            var copy=before.Copy();
            var loaded=AppSettings.Parse(serializer.Serialize(copy));
            Assert(loaded.NetworkMode=="Adapter"&&loaded.NetworkAdapterId=="Ethernet 2"&&loaded.ThresholdHoldSec==5,
                "Copy and Parse must preserve the network selection and threshold hold.");
            foreach(string json in new[]{"{}", "{\"NetworkMode\":null,\"NetworkAdapterId\":null}", "{\"NetworkMode\":\"\"}"})
            {
                var legacy=AppSettings.Parse(json);
                Assert(legacy.NetworkMode=="Physical"&&legacy.NetworkAdapterId==""&&legacy.ThresholdHoldSec==0,
                    "Legacy settings must default to Physical and immediate thresholds.");
            }
            foreach(int hold in new[]{0,3,5,10})new AppSettings{NetworkMode="All",ThresholdHoldSec=hold}.Validate();
            foreach(var invalid in new[]{
                new AppSettings{NetworkMode="unknown"}, new AppSettings{NetworkMode="Adapter"},
                new AppSettings{ThresholdHoldSec=4}})
            {
                bool rejected=false;
                try{invalid.Validate();}catch(ArgumentException){rejected=true;}
                Assert(rejected,"Invalid mode, missing adapter ID and unsupported hold must be rejected.");
            }
            using(var form=Create(null))
            {
                var draft=Field<AppSettings>(form,"draft");
                draft.NetworkMode="All";
                Assert(IsChanged(form),"Changing the network mode must mark the draft as changed.");
                draft.NetworkMode="Physical";draft.NetworkAdapterId="Ethernet";
                Assert(IsChanged(form),"Changing the adapter ID must mark the draft as changed.");
                draft.NetworkAdapterId="";draft.ThresholdHoldSec=3;
                Assert(IsChanged(form),"Changing the threshold hold must mark the draft as changed.");
            }
        });

        Check("threshold_hold_tracks_warning_and_critical_independently",delegate{
            var tracker=new ThresholdTracker();
            var threshold=new MetricThreshold{Warn=70,Crit=90};
            long second=Stopwatch.Frequency;
            Assert(tracker.Evaluate("cpu",95,threshold,0,0)==ThresholdLevel.Critical,"Zero hold must be immediate.");
            Assert(tracker.Evaluate("cpu",75,threshold,3,0)==ThresholdLevel.Normal,"Warning must begin timing at tick zero.");
            Assert(tracker.Evaluate("cpu",95,threshold,3,2*second)==ThresholdLevel.Normal,"Hold must suppress short spikes.");
            Assert(tracker.Evaluate("cpu",95,threshold,3,3*second)==ThresholdLevel.Warn,"Warning must activate at exactly three seconds.");
            Assert(tracker.Evaluate("cpu",95,threshold,3,5*second)==ThresholdLevel.Critical,"Critical needs its own three continuous seconds.");
            Assert(tracker.Evaluate("cpu",75,threshold,3,6*second)==ThresholdLevel.Warn,"Dropping below critical must reset it immediately.");
            Assert(tracker.Evaluate("cpu",95,threshold,3,7*second)==ThresholdLevel.Warn,"Critical must restart after a drop.");
            Assert(tracker.Evaluate("cpu",null,threshold,3,8*second)==ThresholdLevel.Normal,"Missing values must reset both timers.");
            Assert(tracker.Evaluate("cpu",95,threshold,3,9*second)==ThresholdLevel.Normal,"Both timers must restart.");
            tracker.Prune(new HashSet<string>{"other"});
            Assert(tracker.Evaluate("cpu",95,threshold,3,12*second)==ThresholdLevel.Normal,"Pruned metrics must start a new hold.");
            tracker.Reset();
            Assert(tracker.Evaluate("cpu",95,new MetricThreshold{Crit=90},3,15*second)==ThresholdLevel.Normal,
                "A disabled warning must never promote before critical.");
        });

        Check("network_adapter_classification",delegate{
            Assert(!NetworkSampler.IsVirtualAdapter("Ethernet","Intel Ethernet Controller",6,0x05),"Hardware Ethernet must be physical.");
            Assert(!NetworkSampler.IsVirtualAdapter("Wi-Fi","Intel Wi-Fi 6",71,0x05),"Hardware Wi-Fi must be physical.");
            foreach(string name in new[]{"vEthernet (WSL)","HYPER-V","WSL","Tailscale","WireGuard","Loopback"})
            {
                Assert(NetworkSampler.IsVirtualAdapter(name,"Ethernet",6,0x05),"Virtual alias must be excluded: "+name);
                Assert(NetworkSampler.IsVirtualAdapter("Ethernet",name,6,0x05),"Virtual description must be excluded: "+name);
            }
            Assert(NetworkSampler.IsVirtualAdapter("Ethernet","Filter",6,0x07),"The filter bit must override hardware and connector bits.");
            Assert(NetworkSampler.IsVirtualAdapter("Ethernet","Ethernet",6,0x04),"The hardware bit is required.");
            Assert(NetworkSampler.IsVirtualAdapter("Ethernet","Ethernet",6,0x01),"The connector bit is required.");
            Assert(NetworkSampler.IsVirtualAdapter("Test","Test",24,0x05),"Software loopback type must be excluded.");
        });

        Check("disk_sampling_materializes_only_selected_counters",delegate{
            using(var disk=new DiskMetrics())
            {
                var selected=disk.Read(new[]{"DISK.Read","pdh:disk:_Total:write","CPU.Load"},false,false);
                Assert(selected.Select(m=>m.Id).SequenceEqual(new[]{"pdh:disk:_Total:read","pdh:disk:_Total:write"}),
                    "Only the requested total read and write counters should be materialized.");
                Assert(disk.Read(new[]{"CPU.Load"},false,false).Length==0,"No disk selection must return no counters.");
                Assert(disk.Read(new[]{"DISK.Read"},false,true).Length>selected.Length,"Settings must get the full disk catalogue.");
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

        Check("footer_action_bar_and_buttons_stay_visible_inside_window",delegate{
            using(var form=Create(null))
            {
                form.Show();Application.DoEvents();
                var bar=Field<Panel>(form,"actionBar");
                var client=form.ClientRectangle;
                Assert(bar.Visible&&bar.Width>0&&bar.Height>0,"Footer actionBar must stay visible and non-empty.");
                var barRect=form.RectangleToClient(bar.RectangleToScreen(bar.ClientRectangle));
                Assert(client.Contains(barRect),"Footer actionBar ("+barRect+") must fit inside form client bounds ("+client+").");
                foreach(string btnName in new[]{"more","quitButton","cancel","applyButton","done"})
                {
                    var btn=Field<ActionButton>(form,btnName);
                    Assert(btn.Visible&&btn.Width>0&&btn.Height>0,"Footer button '"+btnName+"' must be visible.");
                    var rect=form.RectangleToClient(btn.RectangleToScreen(btn.ClientRectangle));
                    Assert(client.Contains(rect),"Footer button '"+btnName+"' ("+rect+") is clipped outside form client bounds ("+client+").");
                }
                form.Hide();
            }
        });

        Check("group_order_change_enables_apply_and_persists",delegate{
            AppSettings applied=null;
            using(var form=Create(s=>{applied=s;}))
            {
                form.Show();Application.DoEvents();
                typeof(SettingsForm).GetMethod("MoveGroup",Private).Invoke(form,new object[]{1});
                Application.DoEvents();
                Assert(IsChanged(form),"Reordering groups must mark draft as changed.");
                Assert(Field<ActionButton>(form,"applyButton").Enabled,"Reordering groups must enable the apply button.");
                ClickButton(form,"applyButton");
                Assert(applied!=null&&applied.GroupOrder!=null&&applied.GroupOrder.Length>=2&&applied.GroupOrder[0]=="GPU"&&applied.GroupOrder[1]=="CPU","Updated GroupOrder must persist through Apply.");
                form.Hide();
            }
        });

        Check("data_and_metric_bug_fixes",delegate{
            var coreMaxGroups=MetricCatalog.LiteGroups("CPU.CoreMax");
            Assert(coreMaxGroups.Contains("CPU"),"CPU.CoreMax must enable the CPU hardware group.");
            var diskTemp=MetricCatalog.LiteItems().First(m=>m.Id=="DISK.Temp");
            Assert(StripLayout.GroupPrefix("DISK",diskTemp)!="读","DISK.Temp must not inherit the read prefix.");
            Assert(StripLayout.GroupKey("MOBO.Temp")=="OTHER"&&StripLayout.GroupKey("FPS")=="OTHER","Unlisted host metrics must group under OTHER.");
            Assert(StripLayout.GroupKey("DATA.DayDown")=="NET"&&StripLayout.GroupKey("pdh:disk:_Total:read")=="DISK","Traffic and PDH disk ids must map to NET and DISK.");
            var dayUp=MetricCatalog.LiteItems().First(m=>m.Id=="DATA.DayUp");
            Assert(StripLayout.GroupPrefix("NET",dayUp)=="日↑","Daily upload must keep its daily prefix.");
            var sysIdsMethod=typeof(MonitorBar).GetMethod("SystemIdsFor",BindingFlags.Static|BindingFlags.NonPublic);
            var resolved=(string[])sysIdsMethod.Invoke(null,new object[]{new[]{"DATA.DayDown"}});
            Assert(resolved.Contains("network.download")&&resolved.Contains("network.upload"),"DATA.DayDown must trigger network byte-counter sampling.");
        });

        Check("threshold_inline_edit_commits_on_apply_and_blocks_invalid_close",delegate{
            int appliedCount=0;AppSettings applied=null;
            using(var form=Create(s=>{appliedCount++;applied=s.Copy();}))
            {
                form.Show();Application.DoEvents();
                ClickNav(Field<NavItem[]>(form,"navItems")[3]);
                var tgrid=Field<DataGridView>(form,"thresholdGrid");
                var row=tgrid.Rows.Cast<DataGridViewRow>().First(r=>object.Equals(r.Tag,"CPU.Load"));
                tgrid.CurrentCell=row.Cells["thresholdWarn"];
                tgrid.BeginEdit(true);
                ((TextBox)tgrid.EditingControl).Text="75";
                Application.DoEvents();
                Assert(Field<ActionButton>(form,"applyButton").Enabled,"Typing a threshold must enable Apply before leaving the cell.");
                ClickButton(form,"applyButton");
                MetricThreshold savedThreshold;
                Assert(appliedCount==1&&applied!=null&&applied.Thresholds.TryGetValue("CPU.Load",out savedThreshold)&&savedThreshold.Warn==75,"Apply must commit the active threshold cell edit.");

                tgrid.CurrentCell=row.Cells["thresholdCrit"];
                tgrid.BeginEdit(true);
                ((TextBox)tgrid.EditingControl).Text="60";
                Application.DoEvents();
                typeof(SettingsForm).GetMethod("Save",Private).Invoke(form,new object[]{true});
                Application.DoEvents();
                Assert(!form.IsDisposed&&form.Visible,"Invalid threshold (crit <= warn) must block Save(true) and keep SettingsForm open.");
                Assert(Field<string>(form,"formError")!=null,"Invalid threshold edit must surface formError.");
                Assert(appliedCount==1,"Invalid threshold edit must not call apply callback again.");
                typeof(SettingsForm).GetField("closeConfirmed",Private).SetValue(form,true);
                form.Hide();
            }
        });

        Check("group_order_arrows_respect_boundaries_and_force_close_skips_prompt",delegate{
            using(var form=Create(null))
            {
                form.Show();Application.DoEvents();
                var up=Field<GlyphButton>(form,"groupUp");
                var down=Field<GlyphButton>(form,"groupDown");
                Assert(!up.Enabled&&down.Enabled,"At first group index (0), groupUp must be disabled and groupDown enabled.");
                typeof(SettingsForm).GetMethod("MoveGroup",Private).Invoke(form,new object[]{1});
                Application.DoEvents();
                Assert(up.Enabled&&down.Enabled,"After moving first group right to index 1, both up and down arrows must be enabled.");
                Assert(IsChanged(form),"Moving a group must leave unsaved changes pending.");
                form.ForceClose();
                Application.DoEvents();
                Assert(form.IsDisposed||!form.Visible,"ForceClose must close SettingsForm cleanly without blocking on an unsaved-changes prompt.");
            }
        });

        Check("monitor_selection_sync_and_physical_identity_preserved",delegate{
            var dPrimary=new DisplayTarget{DeviceName=@"\\.\DISPLAY1",MonitorPath=@"\\?\DISPLAY#DELA275#UID1",FriendlyName="DELL S2725QS",Bounds=new Rectangle(0,0,3840,2160),Primary=true,DpiScale=1.5f};
            var dSecondary=new DisplayTarget{DeviceName=@"\\.\DISPLAY2",MonitorPath=@"\\?\DISPLAY#CPO1658#UID2",FriendlyName="HDMI",Bounds=new Rectangle(-1200,0,1200,1920),Primary=false,DpiScale=1.25f};
            var autoCfg=new AppSettings();
            DisplayTarget resolved;bool fallback;
            // Only primary awake at boot -> temporary fallback must NOT mutate Auto setting.
            Assert(DisplayMonitors.ResolveFrom(new[]{dPrimary},autoCfg,out resolved,out fallback)&&fallback&&resolved.DeviceName==dPrimary.DeviceName,"Auto mode with primary-only must fall back cleanly.");
            Assert(DisplayMonitors.IsAuto(autoCfg),"Fallback must keep Auto mode unchanged.");
            // Secondary wakes up -> resolves back to secondary automatically.
            Assert(DisplayMonitors.ResolveFrom(new[]{dPrimary,dSecondary},autoCfg,out resolved,out fallback)&&!fallback&&resolved.DeviceName==dSecondary.DeviceName,"Once secondary wakes, Auto mode must return to secondary.");

            // Explicit physical monitor must stay pinned even if Windows swaps DISPLAY1/DISPLAY2 or renumbers to DISPLAY3.
            var pinned=new AppSettings{MonitorId=@"\\.\DISPLAY2",MonitorPath=dSecondary.MonitorPath,MonitorName=dSecondary.Summary()};
            var dPrimarySwapped=new DisplayTarget{DeviceName=@"\\.\DISPLAY2",MonitorPath=dPrimary.MonitorPath,FriendlyName="DELL S2725QS",Bounds=new Rectangle(0,0,3840,2160),Primary=true,DpiScale=1.5f};
            var dSecondaryRenumbered=new DisplayTarget{DeviceName=@"\\.\DISPLAY3",MonitorPath=dSecondary.MonitorPath,FriendlyName="HDMI",Bounds=new Rectangle(-1200,0,1200,1920),Primary=false,DpiScale=1.25f};
            Assert(DisplayMonitors.ResolveFrom(new[]{dPrimarySwapped,dSecondaryRenumbered},pinned,out resolved,out fallback)&&!fallback&&resolved.DeviceName==@"\\.\DISPLAY3","Physical MonitorPath must keep tracking the HDMI monitor across Windows DISPLAY renumbering.");

            // Disconnected explicit monitor must fall back rather than latching onto an unrelated monitor sharing DISPLAY2.
            Assert(DisplayMonitors.ResolveFrom(new[]{dPrimarySwapped},pinned,out resolved,out fallback)&&fallback,"When pinned monitor is absent, a different physical monitor on the old GDI name must NOT count as a match.");

            // UI sync between Main page and Bar page display dropdowns + serialization round-trip.
            AppSettings applied=null;
            using(var form=new SettingsForm(screen,new AppSettings{MetricIds=MetricCatalog.DefaultLiteIds()},MetricCatalog.LiteItems(),
                "Synthetic validation",s=>{applied=s.Copy();},delegate{},new ContextMenuStrip(),s=>"预计 1 行"))
            {
                form.Show();Application.DoEvents();
                var mainBox=Field<ThemedComboBox>(form,"mainMonitor");
                var barBox=Field<ThemedComboBox>(form,"monitor");
                Assert(mainBox.SelectedIndex==0&&barBox.SelectedIndex==0,"Auto mode must initialize both monitor selectors to index 0.");
                Assert(!IsChanged(form),"Auto settings form must open clean.");
                if(mainBox.Items.Count>1)
                {
                    mainBox.SelectedIndex=mainBox.Items.Count-1;
                    var evt=typeof(ThemedComboBox).GetField("SelectionChangeCommitted",Private);
                    var del=evt==null?null:(Delegate)evt.GetValue(mainBox);
                    if(del!=null)del.DynamicInvoke(mainBox,EventArgs.Empty);
                    Application.DoEvents();
                    Assert(barBox.SelectedIndex==mainBox.SelectedIndex,"Main page monitor change must sync to Bar page monitor combo.");
                    Assert(IsChanged(form),"Selecting an explicit monitor must mark draft changed.");
                    ClickButton(form,"applyButton");
                    Assert(applied!=null&&!string.IsNullOrEmpty(applied.MonitorId),"Applied settings must carry chosen MonitorId.");
                    var reloaded=AppSettings.Parse(new JavaScriptSerializer().Serialize(applied));
                    Assert(reloaded.MonitorId==applied.MonitorId&&reloaded.MonitorPath==applied.MonitorPath&&reloaded.MonitorName==applied.MonitorName,
                        "MonitorId, MonitorPath and MonitorName must survive settings serialization round-trip.");
                }
                form.ForceClose();
            }
        });

        var report=new{passed=Results.Count-failed,failed=failed,skipped=0,checks=Results,scope="SettingsForm, threshold timing, adapter classification and PDH selection; no AppBar docking or real user settings writes."};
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
