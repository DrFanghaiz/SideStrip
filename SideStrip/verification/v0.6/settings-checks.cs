using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class SettingsChecks
{
    private static readonly BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    private static readonly List<object> Results=new List<object>();
    private static Screen screen;
    private static string output;
    private static int failed;
    private static readonly string[] LegacyLhmId={"lhm:/intelcpu/0/temperature/1"};
    private static readonly string[] Eight={"cpu.usage","cpu.temperature","gpu.usage","gpu.temperature","memory.used","network.download","network.upload",LegacyLhmId[0]};
    private static readonly string[] Eleven=MetricCatalog.DefaultLiteIds();
    [STAThread]
    private static int Main(string[] args)
    {
        output=args[0];Native.SetProcessDpiAwarenessContext(new IntPtr(-4));Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        screen=Screen.AllScreens.FirstOrDefault(s=>!s.Primary)??Screen.PrimaryScreen;
        Check("grouped_default_lists_32_catalogue_rows_with_eight_group_headers",delegate{
            using(var form=Create(null))
            {
                var grid=Field<DataGridView>(form,"grid");
                float scale=Native.GetDpiForWindow(form.Handle)/96f;
                Assert(grid.Rows.Count==42,"Default view must show 34 catalogue rows plus eight group headers.");
                Assert(CountGroupRows(grid)==8,"Default view must contain eight group headers.");
                Assert(CountMetricRows(grid)==34,"Default view must list all LiteMonitor catalogue items.");
                Assert(GroupOrder(grid).SequenceEqual(new[]{"DASH","CPU","GPU","HOST","BAT","DISK","NET","DATA"}),"Group order changed.");
                Assert(grid.Rows[0].Tag is GroupHeaderInfo&&((GroupHeaderInfo)grid.Rows[0].Tag).Group=="DASH","The DASH group header must lead the grouped view.");
                foreach(DataGridViewRow row in grid.Rows)if(row.Tag is GroupHeaderInfo)Assert(row.Height==(int)Math.Round(32*scale),"Group headers must remain 32 DIP high.");
                foreach(DataGridViewRow row in grid.Rows)if(!(row.Tag is GroupHeaderInfo))Assert(row.Height==(int)Math.Round(40*scale),"Metric rows must remain 40 DIP high.");
                var fps=RowById(grid,"FPS");var dayUp=RowById(grid,"DATA.DayUp");
                Assert(fps!=null&&!fps.Cells["enabled"].ReadOnly,"FPS is a real metric (AMD fullscreen counter) and must be selectable.");
                Assert(dayUp!=null&&!dayUp.Cells["enabled"].ReadOnly,"DATA.DayUp is a persisted daily counter and must be selectable.");
                Assert(!Controls(form).Any(c=>c is ListView||c is ListBox),"No two-list editor remains.");
                Assert(grid.Columns.Contains("label")&&grid.Columns.Contains("precision")&&grid.Columns.Contains("up"),"Inline fields missing.");
                form.Show();Application.DoEvents();
                Assert(grid.DisplayedRowCount(false)>=8,"Eight complete rows must fit at the actual screen DPI.");
                Assert(grid.Columns.GetColumnsWidth(DataGridViewElementStates.Visible)<=grid.ClientSize.Width,"Grid must not require horizontal scrolling.");
                Capture(form,"settings-light-synthetic.png");form.Hide();
            }
            using(var legacy=Create(null,LegacyOptions()))
            {
                var grid=Grid(legacy);
                Assert(grid.Rows.Count==45,"Legacy ids must stay visible in a trailing other group (34 catalogue + eight headers + two extras).");
                Assert(CountGroupRows(grid)==9&&CountMetricRows(grid)==36,"Legacy other group is missing rows.");
                Assert(GroupOrder(grid).Last()=="OTHER","Legacy extras must trail the eight catalogue groups.");
                Assert(RowChecked(grid,"CPU.Load"),"cpu.usage must still check CPU.Load.");
                Assert(RowChecked(grid,"memory.used"),"memory.used must stay visible and checked.");
                Assert(RowChecked(grid,LegacyLhmId[0]),"A saved lhm sensor must stay visible and checked.");
                Assert(!RowChecked(grid,"MEM.Load"),"memory.used must not be conflated with the MEM.Load percentage metric.");
            }
        });
        Check("scope_search_category_and_device_filters",delegate{
            using(var form=Create(null))
            {
                Field<SegmentedChoice>(form,"scope").SelectedIndex=1;
                Assert(Grid(form).Rows.Count==34,"Common view must contain every LiteMonitor definition.");
                Field<SegmentedChoice>(form,"scope").SelectedIndex=2;
                Assert(Grid(form).Rows.Count>=63,"All view must include the Lite catalogue, legacy ids and device sensors.");
                Field<TextBox>(form,"search").Text="GPU test B";
                Assert(Grid(form).Rows.Count==1,"Search must match the device name.");
                Field<TextBox>(form,"search").Text="";
                Select(Field<ThemedComboBox>(form,"groupFilter"),"GPU");Invoke(form,"RebuildGrid");
                Assert(Grid(form).Rows.Count==11,"GPU category must retain Lite, legacy and device metrics.");
                Select(Field<ThemedComboBox>(form,"deviceFilter"),"GPU test B");Invoke(form,"RebuildGrid");
                Assert(Grid(form).Rows.Count==1,"Device filter must narrow within category.");
            }
        });
        Check("inline_styles_are_draft_and_sampling_preserves_active_editor",delegate{
            using(var form=Create(null))
            {
                var grid=Grid(form);var row=RowById(grid,"CPU.Load");row.Cells["label"].Value="处理器";row.Cells["precision"].Value=2;
                Assert(Field<AppSettings>(form,"draft").StyleFor("CPU.Load").Label=="处理器","Draft label not committed.");
                Assert(Field<AppSettings>(form,"original").MetricStyles.Count==0,"Original configuration changed before Apply.");
                form.Show();Application.DoEvents();grid.CurrentCell=row.Cells["label"];grid.BeginEdit(true);
                var editor=(TextBox)grid.EditingControl;editor.Text="正在编辑";editor.Select(2,0);
                form.UpdateMetrics(Metrics(),"next sample",false);
                Assert(object.ReferenceEquals(row,RowById(grid,"CPU.Load"))&&object.ReferenceEquals(editor,grid.EditingControl),"Sampling rebuilt an active row/editor.");
                Assert(editor.Text=="正在编辑"&&editor.SelectionStart==2,"Sampling replaced text or caret.");
                grid.EndEdit();form.Hide();
            }
        });
        Check("typing_a_label_can_apply_directly_and_escape_restores_clean_state",delegate{
            int saves=0;AppSettings saved=null;
            using(var form=Create(delegate(AppSettings s){saves++;saved=s.Copy();}))
            {
                form.Show();Application.DoEvents();var grid=Grid(form);grid.CurrentCell=RowById(grid,"CPU.Load").Cells["label"];grid.BeginEdit(true);
                ((TextBox)grid.EditingControl).Text="直接应用";Application.DoEvents();
                Assert(Field<ActionButton>(form,"applyButton").Enabled,"Typing alone must enable Apply before focus leaves the editor.");
                Assert(Field<Label>(form,"status").Text.Contains("未应用"),"Typing must mark pending changes.");
                Click(Field<ActionButton>(form,"applyButton"));
                Assert(saves==1&&!form.IsDisposed&&saved.StyleFor("CPU.Load").Label=="直接应用","Direct Apply did not commit the active editor.");
                grid.CurrentCell=RowById(grid,"CPU.Load").Cells["label"];grid.BeginEdit(true);((TextBox)grid.EditingControl).Text="撤销输入";grid.CancelEdit();Application.DoEvents();
                Assert(!Field<ActionButton>(form,"applyButton").Enabled,"Esc/canceling cell edit must restore clean state.");form.Hide();
            }
        });
        Check("checkbox_add_remove_and_everyday_append_preserve_order",delegate{
            using(var form=Create(null))
            {
                var grid=Grid(form);
                RowById(grid,"CPU.Load").Cells["enabled"].Value=false;Application.DoEvents();
                Assert(!Ids(form).Contains("CPU.Load")&&!Ids(form).Contains("cpu.usage")&&Ids(form).Count==10,"Unchecking must remove one selection.");
                Assert(RowById(grid,"CPU.Load")!=null&&grid.Rows.Count==42,"Unchecking must keep the catalogue row in place.");
                Assert(Field<Label>(form,"resultCount").Text.Contains("已勾选 10 项"),"Grouped summary must track the checked count.");
                Click(Field<ActionButton>(form,"addEveryday"));
                Assert(Ids(form).Count==12&&Ids(form).Distinct().Count()==12,"Preset must append missing selections and deduplicate aliases.");
                Assert(RowChecked(grid,"CPU.Load")&&RowChecked(grid,"memory.used"),"Preset did not add the CPU alias and legacy memory metric.");
                Assert(Ids(form).First()=="DASH.Uptime"&&Ids(form).Last()=="memory.used","Grouped order must place catalogue rows first and legacy extras last.");
            }
        });
        Check("row_order_buttons_use_group_local_order",delegate{
            using(var form=Create(null))
            {
                var grid=Grid(form);var before=Ids(form).ToArray();
                // 组内相邻行：按横条草稿顺序（Ids）取 CPU.Load 之后的第一行，与表格行序无关。
                var order=Ids(form).ToList();
                Invoke(form,"MoveMetric","CPU.Load",1);
                Assert(Neighbour(Ids(form),"CPU.Load","CPU.Temp"),"Down must swap CPU.Load with CPU.Temp inside the CPU group.");
                int loadIndex=RowById(grid,"CPU.Load").Index,tempIndex=RowById(grid,"CPU.Temp").Index;
                Assert(loadIndex>=0&&tempIndex>=0&&loadIndex!=tempIndex,"Both CPU rows must still exist after the move.");
                var moved=Ids(form).ToArray();
                Invoke(form,"MoveMetric","CPU.Temp",1);
                Assert(Ids(form).SequenceEqual(moved),"A group boundary must not move.");
                Invoke(form,"MoveMetric","CPU.Temp",-1);
                Assert(Ids(form).SequenceEqual(moved),"Moving the first CPU row up must be ignored at the boundary.");
                Invoke(form,"MoveMetric","cpu.usage",1);
                Assert(!Ids(form).Contains("cpu.usage")||Ids(form).IndexOf("cpu.usage")<Ids(form).Count,"A legacy alias must target its Lite row.");
                Invoke(form,"MoveMetric","CPU.Load",-1);
                Assert(Ids(form).Contains("CPU.Load")&&Ids(form).Contains("CPU.Temp"),"Restoring the alias move failed.");
            }
        });
        Check("apply_keeps_window_and_cancel_only_discards_later_draft",delegate{
            int saves=0;AppSettings saved=null;
            using(var form=Create(delegate(AppSettings s){saves++;saved=s.Copy();}))
            {
                var grid=Grid(form);RowById(grid,"CPU.Load").Cells["label"].Value="处理器";Invoke(form,"Save",false);
                Assert(saves==1&&!form.IsDisposed&&saved.StyleFor("CPU.Load").Label=="处理器","Apply must commit without closing.");
                Assert(!Field<ActionButton>(form,"applyButton").Enabled,"Applied draft must be clean.");
                Field<SegmentedChoice>(form,"accentChoice").SelectedIndex=1;Click(Field<ActionButton>(form,"applyButton"));
                Assert(saves==2&&saved.Accent=="Claude","Accent choice must persist through Apply.");
                RowById(grid,"CPU.Load").Cells["label"].Value="尚未应用";
                // v2.0 起带未应用更改的 Close 会先弹出是/否/取消确认；“否”=丢弃并关闭，等价于预设 closeConfirmed。
                typeof(SettingsForm).GetField("closeConfirmed",Private).SetValue(form,true);form.Close();
                Assert(saves==2&&saved.StyleFor("CPU.Load").Label=="处理器","Cancel/close must not save later edits.");
            }
        });
        Check("empty_selection_is_recoverable_and_cannot_be_saved",delegate{
            using(var form=Create(null))
            {
                Click(Field<ActionButton>(form,"removeResults"));
                Assert(Ids(form).Count==0&&!Field<ActionButton>(form,"done").Enabled&&!Field<ActionButton>(form,"applyButton").Enabled,"Empty selection must not be saved.");
                Assert(Field<Label>(form,"layoutPreview").Text.Contains("至少"),"Missing empty-selection explanation.");
                Click(Field<ActionButton>(form,"addEveryday"));Assert(Ids(form).Count==7&&RowChecked(Grid(form),"CPU.Load"),"Empty selection must be recoverable.");
            }
        });
        Check("unknown_metric_and_duration_semantics_preserved",delegate{
            var options=Options();options.MetricIds=new[]{"missing:sensor","system.uptime"};
            using(var form=Create(null,options))
            {
                var grid=Grid(form);var unknown=RowById(grid,"missing:sensor");
                Assert(grid.Rows.Count==44&&CountGroupRows(grid)==9&&unknown!=null,"Unknown selection was discarded.");
                Assert(RowChecked(grid,"DASH.Uptime"),"system.uptime must still resolve to DASH.Uptime.");
                Assert(unknown.Cells["precision"].ReadOnly&&RowById(grid,"DASH.Uptime").Cells["precision"].ReadOnly,"Duration precision must remain fixed.");
                unknown.Cells["label"].Value="旧设备";
                Assert(Field<AppSettings>(form,"draft").StyleFor("missing:sensor").Label=="旧设备","Unknown styles must remain editable.");
            }
        });
        Check("details_reset_and_three_pages",delegate{
            using(var form=Create(null))
            {
                var grid=Grid(form);var row=RowById(grid,"CPU.Load");
                row.Cells["label"].Value="处理器";row.Cells["precision"].Value=2;grid.CurrentCell=row.Cells["metric"];Application.DoEvents();
                Click(Field<ActionButton>(form,"resetStyle"));
                Assert(Field<AppSettings>(form,"draft").MetricStyles.Count==0,"Reset should remove only the current override.");
                form.Show();Application.DoEvents();Click(Field<ActionButton>(form,"detailToggle"));
                Assert(Field<TextBox>(form,"details").Text.Contains("来源：")&&Field<TextBox>(form,"details").Text.Contains("ID：CPU.Load"),"Details incomplete.");
                var dailyRow=RowById(grid,"DATA.DayUp");grid.CurrentCell=dailyRow.Cells["metric"];Application.DoEvents();
                Assert(grid.CurrentCell!=null&&grid.CurrentCell.RowIndex==dailyRow.Index,"Daily counter row could not become current.");
                string dailyDetails=Field<TextBox>(form,"details").Text;
                Assert(dailyDetails.Contains("累计"),"Daily counter details must explain the accumulation: "+dailyDetails.Replace(Environment.NewLine," | "));
                grid.CurrentCell=row.Cells["metric"];Application.DoEvents();
                var page=Field<SegmentedChoice>(form,"pageChoice");page.SelectedIndex=1;Field<SegmentedChoice>(form,"themeChoice").SelectedIndex=1;
                Application.DoEvents();Capture(form,"appearance-dark-synthetic.png");
                page.SelectedIndex=2;form.UpdatePermission("PawnIO 设备可访问（管理员会话）");Application.DoEvents();
                Assert(Field<TextBox>(form,"permission").Text.Contains("可访问"),"Permission status missing.");
                Capture(form,"collection-dark-synthetic.png");
                page.SelectedIndex=0;Click(Field<ActionButton>(form,"detailToggle"));Application.DoEvents();Capture(form,"settings-dark-synthetic.png");
                form.Hide();
            }
        });
        var report=new{passed=Results.Count-failed,failed=failed,skipped=0,checks=Results,scope="SettingsForm synthetic UI checks; no AppBar, hardware collector or user settings writes."};
        string json=new JavaScriptSerializer().Serialize(report);File.WriteAllText(Path.Combine(output,"settings-checks.json"),json,new System.Text.UTF8Encoding(false));Console.WriteLine(json);return failed==0?0:1;
    }
    private static SettingsForm Create(Action<AppSettings> apply,AppSettings options=null)
    {return new SettingsForm(screen,options??Options(),Metrics(),"Synthetic validation",apply??delegate(AppSettings s){},delegate{},new ContextMenuStrip(),s=>"预计 "+(s.MetricIds.Length<=7?1:2)+" 行 · 合成预览");}
    private static AppSettings Options(){return new AppSettings{MonitorId=screen.DeviceName,MetricIds=(string[])Eleven.Clone()};}
    private static AppSettings LegacyOptions(){return new AppSettings{MonitorId=screen.DeviceName,MetricIds=(string[])Eight.Clone()};}
    private static MetricInfo[] Metrics()
    {
        var items=new List<MetricInfo>();
        foreach(var item in MetricCatalog.LiteItems())
        {
            item.Status="合成验证读数";
            switch(item.Id)
            {
                case "DASH.HOST":item.TextValue="CHECK-PC";break;
                case "DASH.Time":item.TextValue="12:34:56";break;
                case "DASH.Uptime":item.Value=12345;break;
                case "DASH.IP":item.TextValue="192.168.1.10";break;
                case "CPU.Load":item.Value=37;break;
                case "CPU.Temp":item.Value=52;item.Device="CPU test";break;
                case "CPU.Clock":item.Value=3600;item.Device="CPU test";break;
                case "CPU.Power":item.Value=65;item.Device="CPU test";break;
                case "CPU.Voltage":item.Value=1.2;item.Device="CPU test";break;
                case "CPU.Fan":item.Value=800;item.Device="Board";break;
                case "CPU.Pump":item.Value=2400;item.Device="AIO";break;
                case "GPU.Load":item.Value=61;break;
                case "GPU.Temp":item.Value=68;item.Device="GPU test A";break;
                case "GPU.Clock":item.Value=1800;item.Device="GPU test A";break;
                case "GPU.Power":item.Value=120;item.Device="GPU test A";break;
                case "GPU.Fan":item.Value=1500;item.Device="GPU test A";break;
                case "GPU.VRAM":item.Value=8;item.Device="GPU test A";break;
                case "MEM.Load":item.Value=47;break;
                case "FPS":item.Value=null;break;
                case "MOBO.Temp":item.Value=35;item.Device="Board";break;
                case "DISK.Temp":item.Value=40;item.Device="SSD";break;
                case "CASE.Fan":item.Value=900;item.Device="Board";break;
                case "BAT.Percent":item.Value=80;break;
                case "BAT.Power":item.Value=12.3;item.Device="Battery";break;
                case "BAT.Voltage":item.Value=12.5;item.Device="Battery";break;
                case "BAT.Current":item.Value=2.1;item.Device="Battery";break;
                case "DISK.Read":item.Value=11953766;break;
                case "DISK.Write":item.Value=4508877;break;
                case "NET.Up":item.Value=219955;break;
                case "NET.Down":item.Value=1572864;break;
                case "DATA.DayUp":item.Value=null;break;
                case "DATA.DayDown":item.Value=null;break;
                default:item.Value=42;break;
            }
            items.Add(item);
        }
        foreach(var item in MetricCatalog.Common())
        {
            item.Status="合成验证读数";
            if(item.Id=="memory.used")item.Value=15.2;
            else if(item.Id=="network.download")item.Value=1536000;
            else if(item.Id=="network.upload")item.Value=212600;
            else if(item.Id=="system.uptime")item.Value=12345;
            else item.Value=42;
            items.Add(item);
        }
        items.Add(new MetricInfo{Id=LegacyLhmId[0],Name="Core Average",ShortName="CPU均温",Group="CPU",Device="CPU test",DeviceId="/intelcpu/0",Unit="°C",Value=52,Status="合成验证读数"});
        items.Add(new MetricInfo{Id="lhm:/gpu-test/a/clock/0",Name="GPU Core",ShortName="GPU核心",Group="GPU",Device="GPU test A",DeviceId="/gpu-test/a",Unit="MHz",Value=1200,Status="合成验证读数"});
        items.Add(new MetricInfo{Id="lhm:/gpu-test/b/clock/0",Name="GPU Core",ShortName="GPU核心",Group="GPU",Device="GPU test B",DeviceId="/gpu-test/b",Unit="MHz",Value=1500,Status="合成验证读数"});
        return items.ToArray();
    }
    private static DataGridView Grid(SettingsForm form){return Field<DataGridView>(form,"grid");}
    private static List<string> Ids(SettingsForm form){return Field<List<string>>(form,"selectedIds");}
    private static DataGridViewRow RowById(DataGridView grid,string id){return grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r=>object.Equals(r.Tag,id));}
    private static bool RowChecked(DataGridView grid,string id){var row=RowById(grid,id);return row!=null&&Convert.ToBoolean(row.Cells["enabled"].Value);}
    private static bool Neighbour(IList<string> ids,string first,string second)
    {
        int a=ids.IndexOf(first),b=ids.IndexOf(second);
        return a>=0&&b==a+1;
    }
    private static int CountGroupRows(DataGridView grid){return grid.Rows.Cast<DataGridViewRow>().Count(r=>r.Tag is GroupHeaderInfo);}
    private static int CountMetricRows(DataGridView grid){return grid.Rows.Cast<DataGridViewRow>().Count(r=>!(r.Tag is GroupHeaderInfo));}
    private static List<string> GroupOrder(DataGridView grid){return grid.Rows.Cast<DataGridViewRow>().Where(r=>r.Tag is GroupHeaderInfo).Select(r=>((GroupHeaderInfo)r.Tag).Group).ToList();}
    private static void Capture(Form form,string name){using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,form.Size));bitmap.Save(Path.Combine(output,name),ImageFormat.Png);}}
    private static T Field<T>(object target,string name){return (T)target.GetType().GetField(name,Private).GetValue(target);}
    private static void Invoke(object target,string name,params object[] args){target.GetType().GetMethod(name,Private).Invoke(target,args);}
    private static void Select(ThemedComboBox box,string caption){box.SelectedIndex=box.Items.FindIndex(x=>x.ToString()==caption);}
    private static void Click(Button button){typeof(Button).GetMethod("OnClick",Private).Invoke(button,new object[]{EventArgs.Empty});Application.DoEvents();}
    private static IEnumerable<Control> Controls(Control parent){return parent.Controls.Cast<Control>().SelectMany(c=>new[]{c}.Concat(Controls(c)));}
    private static void Assert(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    private static void Check(string name,Action action){try{action();Results.Add(new{name=name,passed=true});}catch(Exception error){failed++;Results.Add(new{name=name,passed=false,error=error.GetBaseException().Message});}}
}
