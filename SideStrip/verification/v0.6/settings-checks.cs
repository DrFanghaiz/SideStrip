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
    private static readonly string[] Eight={"cpu.usage","cpu.temperature","gpu.usage","gpu.temperature","memory.used","network.download","network.upload","lhm:/intelcpu/0/temperature/1"};
    [STAThread]
    private static int Main(string[] args)
    {
        output=args[0];Native.SetProcessDpiAwarenessContext(new IntPtr(-4));Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        screen=Screen.AllScreens.FirstOrDefault(s=>!s.Primary)??Screen.PrimaryScreen;
        Check("selected_only_default_eight_rows_and_no_dual_list",delegate{
            using(var form=Create(null))
            {
                var grid=Field<DataGridView>(form,"grid");Assert(grid.Rows.Count==8,"Default view must show eight chosen metrics.");
                Assert(!Controls(form).Any(c=>c is ListView||c is ListBox),"No two-list editor remains.");
                Assert(grid.Columns.Contains("label")&&grid.Columns.Contains("precision")&&grid.Columns.Contains("up"),"Inline fields missing.");
                form.Show();Application.DoEvents();
                Assert(grid.DisplayedRowCount(false)>=8,"Eight complete rows must fit at the actual screen DPI.");
                Assert(grid.Columns.GetColumnsWidth(DataGridViewElementStates.Visible)<=grid.ClientSize.Width,"Grid must not require horizontal scrolling.");
                Capture(form,"settings-light-synthetic.png");form.Hide();
            }
        });
        Check("scope_search_category_and_device_filters",delegate{
            using(var form=Create(null))
            {
                Field<SegmentedChoice>(form,"scope").SelectedIndex=1;
                Assert(Grid(form).Rows.Count==32,"Common view must contain 32 LiteMonitor definitions.");
                Field<SegmentedChoice>(form,"scope").SelectedIndex=2;
                Assert(Grid(form).Rows.Count==61,"All view must include the Lite catalogue, legacy ids and device sensors.");
                Field<TextBox>(form,"search").Text="GPU test B";
                Assert(Grid(form).Rows.Count==1,"Search must match the device name.");
                Field<TextBox>(form,"search").Text="";
                Select(Field<ThemedComboBox>(form,"groupFilter"),"GPU");Invoke(form,"RebuildGrid");
                Assert(Grid(form).Rows.Count==10,"GPU category must retain Lite, legacy and device metrics.");
                Select(Field<ThemedComboBox>(form,"deviceFilter"),"GPU test B");Invoke(form,"RebuildGrid");
                Assert(Grid(form).Rows.Count==1,"Device filter must narrow within category.");
            }
        });
        Check("inline_styles_are_draft_and_sampling_preserves_active_editor",delegate{
            using(var form=Create(null))
            {
                var grid=Grid(form);var row=grid.Rows[0];row.Cells["label"].Value="处理器";row.Cells["precision"].Value=2;
                Assert(Field<AppSettings>(form,"draft").StyleFor("cpu.usage").Label=="处理器","Draft label not committed.");
                Assert(Field<AppSettings>(form,"original").MetricStyles.Count==0,"Original configuration changed before Apply.");
                form.Show();Application.DoEvents();grid.CurrentCell=row.Cells["label"];grid.BeginEdit(true);
                var editor=(TextBox)grid.EditingControl;editor.Text="正在编辑";editor.Select(2,0);
                form.UpdateMetrics(Metrics(),"next sample",false);
                Assert(object.ReferenceEquals(row,grid.Rows[0])&&object.ReferenceEquals(editor,grid.EditingControl),"Sampling rebuilt an active row/editor.");
                Assert(editor.Text=="正在编辑"&&editor.SelectionStart==2,"Sampling replaced text or caret.");
                grid.EndEdit();form.Hide();
            }
        });
        Check("typing_a_label_can_apply_directly_and_escape_restores_clean_state",delegate{
            int saves=0;AppSettings saved=null;
            using(var form=Create(delegate(AppSettings s){saves++;saved=s.Copy();}))
            {
                form.Show();Application.DoEvents();var grid=Grid(form);grid.CurrentCell=grid.Rows[0].Cells["label"];grid.BeginEdit(true);
                ((TextBox)grid.EditingControl).Text="直接应用";Application.DoEvents();
                Assert(Field<ActionButton>(form,"applyButton").Enabled,"Typing alone must enable Apply before focus leaves the editor.");
                Assert(Field<Label>(form,"status").Text.Contains("未应用"),"Typing must mark pending changes.");
                Click(Field<ActionButton>(form,"applyButton"));
                Assert(saves==1&&!form.IsDisposed&&saved.StyleFor("cpu.usage").Label=="直接应用","Direct Apply did not commit the active editor.");
                grid.CurrentCell=grid.Rows[0].Cells["label"];grid.BeginEdit(true);((TextBox)grid.EditingControl).Text="撤销输入";grid.CancelEdit();Application.DoEvents();
                Assert(!Field<ActionButton>(form,"applyButton").Enabled,"Esc/canceling cell edit must restore clean state.");form.Hide();
            }
        });
        Check("checkbox_add_remove_and_everyday_append_preserve_order",delegate{
            using(var form=Create(null))
            {
                Grid(form).Rows[0].Cells["enabled"].Value=false;Application.DoEvents();
                Assert(!Ids(form).Contains("cpu.usage")&&Grid(form).Rows.Count==7,"Unchecking must remove one selected row.");
                Click(Field<ActionButton>(form,"addEveryday"));
                Assert(Ids(form).Count==8&&Ids(form).Last()=="cpu.usage"&&Ids(form)[0]=="cpu.temperature","Preset must append missing metrics without replacing user order.");
                Assert(Ids(form).Distinct().Count()==8,"Preset added duplicate metrics.");
            }
        });
        Check("row_order_buttons_use_global_metric_order",delegate{
            using(var form=Create(null))
            {
                Invoke(form,"MoveMetric","gpu.usage",-1);Assert(Ids(form)[1]=="gpu.usage","Up did not change saved order.");
                Invoke(form,"MoveMetric","gpu.usage",1);Assert(Ids(form).SequenceEqual(Eight),"Down did not restore order.");
                Invoke(form,"MoveMetric","cpu.usage",-1);Assert(Ids(form).SequenceEqual(Eight),"Moving first row corrupted order.");
            }
        });
        Check("apply_keeps_window_and_cancel_only_discards_later_draft",delegate{
            int saves=0;AppSettings saved=null;
            using(var form=Create(delegate(AppSettings s){saves++;saved=s.Copy();}))
            {
                Grid(form).Rows[0].Cells["label"].Value="处理器";Invoke(form,"Save",false);
                Assert(saves==1&&!form.IsDisposed&&saved.StyleFor("cpu.usage").Label=="处理器","Apply must commit without closing.");
                Assert(!Field<ActionButton>(form,"applyButton").Enabled,"Applied draft must be clean.");
                Field<SegmentedChoice>(form,"accentChoice").SelectedIndex=1;Click(Field<ActionButton>(form,"applyButton"));
                Assert(saves==2&&saved.Accent=="Claude","Accent choice must persist through Apply.");
                Grid(form).Rows[0].Cells["label"].Value="尚未应用";form.Close();
                Assert(saves==2&&saved.StyleFor("cpu.usage").Label=="处理器","Cancel/close must not save later edits.");
            }
        });
        Check("empty_selection_is_recoverable_and_cannot_be_saved",delegate{
            using(var form=Create(null))
            {
                Click(Field<ActionButton>(form,"removeResults"));
                Assert(Ids(form).Count==0&&!Field<ActionButton>(form,"done").Enabled&&!Field<ActionButton>(form,"applyButton").Enabled,"Empty selection must not be saved.");
                Assert(Field<Label>(form,"layoutPreview").Text.Contains("至少"),"Missing empty-selection explanation.");
                Click(Field<ActionButton>(form,"addEveryday"));Assert(Ids(form).Count==7,"Empty selection must be recoverable.");
            }
        });
        Check("unknown_metric_and_duration_semantics_preserved",delegate{
            var options=Options();options.MetricIds=new[]{"missing:sensor","system.uptime"};
            using(var form=Create(null,options))
            {
                Assert(Grid(form).Rows.Count==2,"Unknown selection was discarded.");
                Assert(Grid(form).Rows[1].Cells["precision"].ReadOnly,"Duration precision must remain fixed.");
                Grid(form).Rows[0].Cells["label"].Value="旧设备";
                Assert(Field<AppSettings>(form,"draft").StyleFor("missing:sensor").Label=="旧设备","Unknown styles must remain editable.");
            }
        });
        Check("details_reset_and_three_pages",delegate{
            using(var form=Create(null))
            {
                Grid(form).Rows[0].Cells["label"].Value="处理器";Grid(form).Rows[0].Cells["precision"].Value=2;
                Click(Field<ActionButton>(form,"resetStyle"));
                Assert(Field<AppSettings>(form,"draft").MetricStyles.Count==0,"Reset should remove only the current override.");
                form.Show();Application.DoEvents();Click(Field<ActionButton>(form,"detailToggle"));
                Assert(Field<TextBox>(form,"details").Text.Contains("来源：")&&Field<TextBox>(form,"details").Text.Contains("ID：cpu.usage"),"Details incomplete.");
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
    private static AppSettings Options(){return new AppSettings{MonitorId=screen.DeviceName,MetricIds=(string[])Eight.Clone()};}
    private static MetricInfo[] Metrics()
    {
        var items=MetricCatalog.Common().ToList();foreach(var item in items){item.Value=42;item.Status="合成验证读数";}
        items.Single(m=>m.Id=="memory.used").Value=15.2;items.Single(m=>m.Id=="network.download").Value=1536000;items.Single(m=>m.Id=="network.upload").Value=212600;
        items.Add(new MetricInfo{Id=Eight[7],Name="Core Average",ShortName="CPU均温",Group="CPU",Device="CPU test",DeviceId="/intelcpu/0",Unit="°C",Value=52,Status="合成验证读数"});
        items.Add(new MetricInfo{Id="lhm:/gpu-test/a/clock/0",Name="GPU Core",ShortName="GPU核心",Group="GPU",Device="GPU test A",DeviceId="/gpu-test/a",Unit="MHz",Value=1200});
        items.Add(new MetricInfo{Id="lhm:/gpu-test/b/clock/0",Name="GPU Core",ShortName="GPU核心",Group="GPU",Device="GPU test B",DeviceId="/gpu-test/b",Unit="MHz",Value=1500});return items.ToArray();
    }
    private static void Capture(Form form,string name){using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,form.Size));bitmap.Save(Path.Combine(output,name),ImageFormat.Png);}}
    private static DataGridView Grid(SettingsForm form){return Field<DataGridView>(form,"grid");}
    private static List<string> Ids(SettingsForm form){return Field<List<string>>(form,"selectedIds");}
    private static T Field<T>(object target,string name){return (T)target.GetType().GetField(name,Private).GetValue(target);}
    private static void Invoke(object target,string name,params object[] args){target.GetType().GetMethod(name,Private).Invoke(target,args);}
    private static void Select(ThemedComboBox box,string caption){box.SelectedIndex=box.Items.FindIndex(x=>x.ToString()==caption);}
    private static void Click(Button button){typeof(Button).GetMethod("OnClick",Private).Invoke(button,new object[]{EventArgs.Empty});Application.DoEvents();}
    private static IEnumerable<Control> Controls(Control parent){return parent.Controls.Cast<Control>().SelectMany(c=>new[]{c}.Concat(Controls(c)));}
    private static void Assert(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    private static void Check(string name,Action action){try{action();Results.Add(new{name=name,passed=true});}catch(Exception error){failed++;Results.Add(new{name=name,passed=false,error=error.GetBaseException().Message});}}
}
