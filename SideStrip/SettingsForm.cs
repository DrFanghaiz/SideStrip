using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed class SettingsForm : Form
{
    private static readonly string[] Themes={"Light","Dark","System"};
    private static readonly int[] Intervals={500,1000,2000,5000};
    private static readonly string[] Everyday={"cpu.usage","cpu.temperature","gpu.usage","gpu.temperature","memory.used","network.download","network.upload"};
    private readonly Action<AppSettings> apply;
    private readonly Action requestDiscovery;
    private readonly Func<AppSettings,string> previewLayout;
    private readonly ContextMenuStrip monitorMenu;
    private AppSettings original,draft;
    private readonly List<string> selectedIds;
    private readonly Dictionary<string,MetricInfo> catalogue=new Dictionary<string,MetricInfo>(StringComparer.Ordinal);
    private readonly HashSet<string> commonIds=new HashSet<string>(MetricCatalog.Common().Select(m=>m.Id),StringComparer.Ordinal);
    private readonly float scale;
    private readonly Font bodyFont,smallFont,titleFont;
    private Palette colors;
    private readonly Panel header=new Panel(),footer=new Panel(),pages=new Panel();
    private readonly Panel metricPage=new Panel(),appearancePage=new Panel(),collectionPage=new Panel();
    private readonly Panel toolbar=new Panel(),summary=new Panel(),detailPanel=new Panel(),searchFrame=new Panel();
    private readonly SegmentedChoice pageChoice=new SegmentedChoice(new[]{"横条指标","外观","采集"});
    private readonly SegmentedChoice scope=new SegmentedChoice(new[]{"已显示","常用","全部"});
    private readonly SegmentedChoice themeChoice=new SegmentedChoice(new[]{"浅色","深色","跟随系统"});
    private readonly SegmentedChoice accentChoice=new SegmentedChoice(new[]{"Apple 蓝","Claude 陶土"});
    private readonly SegmentedChoice intervalChoice=new SegmentedChoice(new[]{"0.5 秒","1 秒","2 秒","5 秒"});
    private readonly ThemedComboBox groupFilter=new ThemedComboBox(),deviceFilter=new ThemedComboBox(),monitor=new ThemedComboBox(),gpu=new ThemedComboBox();
    private readonly TextBox search=new TextBox(),details=new TextBox(),permission=new TextBox();
    private readonly DataGridView grid=new DataGridView();
    private readonly Label context=new Label(),layoutPreview=new Label(),resultCount=new Label(),emptyState=new Label(),status=new Label(),discoveryStatus=new Label();
    private readonly ActionButton addEveryday=new ActionButton(),addResults=new ActionButton(),removeResults=new ActionButton(),clearFilters=new ActionButton();
    private readonly ActionButton detailToggle=new ActionButton(),resetStyle=new ActionButton(),discover=new ActionButton();
    private readonly ActionButton more=new ActionButton(),cancel=new ActionButton(),applyButton=new ActionButton(),done=new ActionButton();
    private readonly GlyphButton dismiss=new GlyphButton();
    private readonly ToolTip tips=new ToolTip{AutoPopDelay=20000};
    private readonly StripPreview preview=new StripPreview();
    private readonly Dictionary<string,float> screenScales=new Dictionary<string,float>(StringComparer.Ordinal);
    private Label previewCaption;
    private Label searchHint;
    private string formError,lastMessage="",lastDefinition="";
    private bool updating,discovering,initialized;
    private int hoverRow=-1;

    public SettingsForm(Screen screen,AppSettings current,MetricInfo[] metrics,string message,
        Action<AppSettings> applySettings,Action requestDiscovery,ContextMenuStrip monitorMenu,Func<AppSettings,string> previewLayout=null)
    {
        original=current.Copy();draft=current.Copy();selectedIds=new List<string>(current.MetricIds);
        apply=applySettings;this.requestDiscovery=requestDiscovery;this.monitorMenu=monitorMenu;this.previewLayout=previewLayout;
        Text="SideStrip 设置";AccessibleName="SideStrip 监控设置";FormBorderStyle=FormBorderStyle.None;
        AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;ShowInTaskbar=true;TopMost=true;DoubleBuffered=true;
        Bounds=new Rectangle(screen.Bounds.Right-774,screen.Bounds.Top+14,760,720);
        scale=Native.GetDpiForWindow(Handle)/96f;
        var area=screen.WorkingArea;
        if(area.Width<P(760)+P(28)||area.Height<P(720)+P(28))area=screen.Bounds;
        Size=new Size(Math.Min(P(760),area.Width-P(28)),Math.Min(P(720),area.Height-P(28)));
        Location=new Point(area.Right-Width-P(14),area.Top+P(14));
        bodyFont=new Font("Microsoft YaHei UI",13*scale,FontStyle.Regular,GraphicsUnit.Pixel);
        smallFont=new Font("Microsoft YaHei UI",11*scale,FontStyle.Regular,GraphicsUnit.Pixel);
        titleFont=new Font("Microsoft YaHei UI",20*scale,FontStyle.Bold,GraphicsUnit.Pixel);
        Font=bodyFont;colors=Palette.For(current.Theme,current.Accent);
        int round=2;Native.DwmSetWindowAttribute(Handle,33,ref round,sizeof(int));

        header.Name="settingsHeader";header.Dock=DockStyle.Top;header.Height=P(120);header.MouseDown+=DragWindow;
        footer.Name="settingsFooter";footer.Dock=DockStyle.Bottom;footer.Height=P(68);
        pages.Dock=DockStyle.Fill;Controls.Add(pages);Controls.Add(footer);Controls.Add(header);
        var heading=LabelAt(header,"监控设置",24,17,300,29,titleFont);heading.MouseDown+=DragWindow;
        PlaceLabel(header,context,"",24,51,650,20,smallFont);context.Name="monitorContext";context.MouseDown+=DragWindow;
        dismiss.Name="dismiss";dismiss.Glyph="close";dismiss.RoundBackground=true;dismiss.ScaleFactor=scale;
        dismiss.AccessibleName="关闭设置，丢弃未应用的更改";dismiss.Click+=delegate{Close();};header.Controls.Add(dismiss);
        SegmentAt(header,pageChoice,"settingsPage","设置分类",24,80,712,32);
        foreach(var page in new[]{metricPage,appearancePage,collectionPage}){page.Dock=DockStyle.Fill;pages.Controls.Add(page);}
        metricPage.Name="metricsPage";appearancePage.Name="appearancePage";collectionPage.Name="collectionPage";
        appearancePage.Visible=collectionPage.Visible=false;metricPage.BringToFront();
        pageChoice.SelectedIndexChanged+=delegate{ShowPage();};

        toolbar.Dock=DockStyle.Top;toolbar.Height=P(92);metricPage.Controls.Add(toolbar);
        SegmentAt(toolbar,scope,"metricScope","指标范围",24,5,264,32);
        ButtonAt(toolbar,addEveryday,"addEveryday","添加常用 7 项",310,5,146);
        addEveryday.AccessibleDescription="追加 CPU、CPU 温度、GPU、GPU 温度、内存、下载和上传；保留现有指标。";
        addEveryday.Click+=delegate{if(!FinishEdit())return;foreach(string id in Everyday)if(!selectedIds.Contains(id))selectedIds.Add(id);ShowSelected();Changed();};
        ButtonAt(toolbar,addResults,"addResults","勾选结果",466,5,92);
        ButtonAt(toolbar,removeResults,"removeResults","取消勾选",568,5,92);
        addResults.Click+=delegate{if(!FinishEdit())return;foreach(var metric in Filtered())if(!selectedIds.Contains(metric.Id))selectedIds.Add(metric.Id);RebuildGrid();Changed();};
        removeResults.Click+=delegate{if(!FinishEdit())return;var ids=new HashSet<string>(Filtered().Select(m=>m.Id),StringComparer.Ordinal);selectedIds.RemoveAll(ids.Contains);RebuildGrid();Changed();};
        searchFrame.SetBounds(P(24),P(48),P(260),P(34));toolbar.Controls.Add(searchFrame);
        searchFrame.Paint+=delegate(object sender,PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            var r=new RectangleF(0,0,searchFrame.Width-1,searchFrame.Height-1);
            Ui.Lift(g,r,P(8),12);Ui.Fill(g,colors.Surface,r,P(8));
            if(search.Focused)
            {
                using(var glow=new Pen(Color.FromArgb(36,colors.Accent),P(4)))using(var path=Ui.Round(r,P(8)))g.DrawPath(glow,path);
                using(var path=Ui.Round(new RectangleF(1,1,r.Width-2,r.Height-2),P(7)))using(var pen=new Pen(colors.Accent,1.5f))g.DrawPath(pen,path);
            }
            else using(var path=Ui.Round(r,P(8)))using(var pen=new Pen(colors.Line,1f))g.DrawPath(pen,path);
            using(var pen=new Pen(colors.Muted,1.4f)){pen.StartCap=pen.EndCap=LineCap.Round;g.DrawEllipse(pen,P(12),P(11),P(9),P(9));g.DrawLine(pen,P(19),P(18),P(23),P(22));}
        };
        search.Name="metricSearch";search.AccessibleName="搜索指标或设备";search.BorderStyle=BorderStyle.None;search.Font=bodyFont;
        search.SetBounds(P(36),P(8),P(212),P(22));searchFrame.Controls.Add(search);
        searchHint=LabelAt(searchFrame,"搜索指标或设备",36,8,212,22,bodyFont);
        searchHint.Cursor=Cursors.IBeam;searchHint.Click+=delegate{search.Focus();};searchFrame.Click+=delegate{search.Focus();};
        search.GotFocus+=delegate{searchFrame.Invalidate();searchHint.Visible=false;};
        search.LostFocus+=delegate{searchFrame.Invalidate();searchHint.Visible=search.Text.Length==0;};
        search.TextChanged+=delegate{searchHint.Visible=search.Text.Length==0&&!search.Focused;};
        ComboAt(toolbar,groupFilter,"groupFilter","指标分类",294,48,142);
        ComboAt(toolbar,deviceFilter,"deviceFilter","设备筛选",446,48,210);
        ButtonAt(toolbar,clearFilters,"clearFilters","清除",666,49,70);clearFilters.Quiet=true;
        clearFilters.Click+=delegate{search.Text="";groupFilter.SelectedIndex=deviceFilter.SelectedIndex=0;RebuildGrid();};
        groupFilter.Items.Add(new Choice("","全部分类"));groupFilter.SelectedIndex=0;
        deviceFilter.Items.Add(new Choice("","全部设备"));deviceFilter.SelectedIndex=0;

        summary.Dock=DockStyle.Bottom;summary.Height=P(54);metricPage.Controls.Add(summary);
        PlaceLabel(summary,layoutPreview,"",24,7,500,22,bodyFont);layoutPreview.Name="layoutPreview";
        PlaceLabel(summary,resultCount,"",24,31,500,17,smallFont);resultCount.Name="resultCount";
        ButtonAt(summary,detailToggle,"detailToggle","来源与读取状态",568,11,168);detailToggle.Quiet=true;
        detailToggle.Click+=delegate{detailPanel.Visible=!detailPanel.Visible;detailToggle.Text=detailPanel.Visible?"收起详情":"来源与读取状态";UpdateDetail();};
        detailPanel.Dock=DockStyle.Bottom;detailPanel.Height=P(130);detailPanel.Visible=false;metricPage.Controls.Add(detailPanel);
        ReadOnlyAt(detailPanel,details,"metricDetail","当前指标的设备、来源、状态及完整 ID",24,6,712,78);
        ButtonAt(detailPanel,resetStyle,"resetStyle","恢复此项默认显示",24,90,180);resetStyle.Quiet=true;
        resetStyle.Click+=delegate{if(CurrentId==null||!FinishEdit())return;draft.MetricStyles.Remove(CurrentId);updating=true;SyncRow(grid.CurrentRow,true);updating=false;Changed();UpdateDetail();};
        LabelAt(detailPanel,"只恢复当前指标的简称与精度。",218,96,450,20,smallFont);
        ConfigureGrid();
        var gridHost=new Panel{Dock=DockStyle.Fill,Padding=new Padding(P(24),0,P(24),0)};
        gridHost.Controls.Add(grid);metricPage.Controls.Add(gridHost);gridHost.BringToFront();
        emptyState.Name="emptyState";emptyState.Font=bodyFont;emptyState.TextAlign=ContentAlignment.MiddleCenter;emptyState.Dock=DockStyle.Fill;
        gridHost.Controls.Add(emptyState);emptyState.Visible=false;

        LabelAt(appearancePage,"主题",24,30,130,30,bodyFont);
        SegmentAt(appearancePage,themeChoice,"themeChoice","外观主题",170,26,566,36);themeChoice.SelectedIndex=Array.IndexOf(Themes,current.Theme);
        LabelAt(appearancePage,"配色",24,86,130,30,bodyFont);
        SegmentAt(appearancePage,accentChoice,"accentChoice","配色主题",170,82,566,36);accentChoice.SelectedIndex=current.Accent=="Claude"?1:0;
        LabelAt(appearancePage,"Apple 蓝为默认，Claude 陶土可选；配色会即时反映在下方预览。",24,132,712,20,smallFont);
        LabelAt(appearancePage,"停靠显示器",24,178,130,30,bodyFont);
        ComboAt(appearancePage,monitor,"monitor","停靠显示器",170,174,566);
        foreach(var display in Screen.AllScreens)monitor.Items.Add(new Choice(display.DeviceName,display.DeviceName.Replace(@"\\.\DISPLAY","显示器 ")+(display.Primary?" · 主屏":" · 副屏")));
        SelectChoice(monitor,current.MonitorId);
        LabelAt(appearancePage,"横条固定在所选屏幕顶部，普通最大化窗口会自动让出空间。\n显示项较多时自动增加行数，隐藏或退出后归还空间。",24,226,712,56,bodyFont);
        LabelAt(appearancePage,"横条预览",24,302,300,24,bodyFont);
        preview.Name="stripPreview";preview.AccessibleName="横条外观预览";preview.Lookup=Find;preview.ScaleFactor=scale;
        preview.SetBounds(P(24),P(334),P(712),P(64));appearancePage.Controls.Add(preview);
        previewCaption=LabelAt(appearancePage,"按实际宽度缩放；显示当前读数。",24,P(400),712,20,smallFont);
        preview.SizeChanged+=delegate{previewCaption.Top=preview.Bottom+P(8);};

        LabelAt(collectionPage,"刷新间隔",24,24,130,30,bodyFont);
        SegmentAt(collectionPage,intervalChoice,"intervalChoice","刷新间隔",170,20,566,36);intervalChoice.SelectedIndex=Array.IndexOf(Intervals,current.IntervalMs);
        LabelAt(collectionPage,"默认显卡",24,91,130,30,bodyFont);
        ComboAt(collectionPage,gpu,"gpu","常用 GPU 指标的默认显卡",170,87,566);
        gpu.Items.Add(new Choice("","自动选择"));if(current.GpuId.Length!=0)gpu.Items.Add(new Choice(current.GpuId,"已保存显卡 · 暂不可用"));SelectChoice(gpu,current.GpuId);
        LabelAt(collectionPage,"默认显卡用于常用 GPU 指标。选择设备专属传感器时，始终读取对应设备。",24,144,712,43,smallFont);
        LabelAt(collectionPage,"硬件读取",24,215,500,24,bodyFont);
        ReadOnlyAt(collectionPage,permission,"permissionStatus","硬件读取权限",24,254,712,40);
        LabelAt(collectionPage,"启动时由 Windows 请求管理员权限，用于读取温度、频率与功耗。",24,306,712,25,smallFont);
        ButtonAt(collectionPage,discover,"discover","刷新设备与指标",24,356,180);
        discover.Click+=delegate{discovering=true;formError=null;UpdateStatus();requestDiscovery();};
        PlaceLabel(collectionPage,discoveryStatus,"",220,355,516,45,smallFont);discoveryStatus.Name="discoveryStatus";
        LabelAt(collectionPage,"未选用的硬件组不持续采样；隐藏横条会暂停周期采样。",24,428,712,25,smallFont);

        ButtonAt(footer,more,"barMenu","更多",24,18,70);more.Quiet=true;more.AccessibleName="SideStrip 菜单：隐藏或退出";
        more.Click+=delegate{this.monitorMenu.Show(more,new Point(0,more.Height));};
        PlaceLabel(footer,status,"",110,22,320,25,smallFont);status.Name="draftStatus";
        ButtonAt(footer,cancel,"cancel","取消",454,18,86);cancel.Click+=delegate{Close();};
        ButtonAt(footer,applyButton,"apply","应用",550,18,86);applyButton.Click+=delegate{Save(false);};
        ButtonAt(footer,done,"save","完成",646,18,90);done.Primary=true;done.Click+=delegate{Save(true);};
        CancelButton=cancel;
        // Enter belongs to the row editor; completing an edit must not close settings.
        scope.SelectedIndexChanged+=delegate{if(!initialized)return;if(scope.SelectedIndex==0){search.Text="";groupFilter.SelectedIndex=deviceFilter.SelectedIndex=0;}RebuildGrid();};
        search.TextChanged+=delegate{if(initialized)RebuildGrid();};
        groupFilter.SelectionChangeCommitted+=delegate{RebuildGrid();};deviceFilter.SelectionChangeCommitted+=delegate{RebuildGrid();};
        themeChoice.SelectedIndexChanged+=delegate{ApplyPalette();Changed();};
        accentChoice.SelectedIndexChanged+=delegate{ApplyPalette();Changed();};
        intervalChoice.SelectedIndexChanged+=delegate{Changed();};monitor.SelectionChangeCommitted+=delegate{Changed();};gpu.SelectionChangeCommitted+=delegate{Changed();};
        Resize+=delegate{Arrange();};
        initialized=true;Arrange();ApplyPalette();UpdateMetrics(metrics,message,false);UpdatePreview();UpdateStatus();
    }

    private int P(float value){return (int)Math.Round(value*scale);}
    private Label LabelAt(Control parent,string text,int x,int y,int w,int h,Font font)
    {var label=new Label();PlaceLabel(parent,label,text,x,y,w,h,font);return label;}
    private void PlaceLabel(Control parent,Label label,string text,int x,int y,int w,int h,Font font)
    {label.Text=text;label.Font=font;label.AutoEllipsis=true;label.SetBounds(P(x),P(y),P(w),P(h));parent.Controls.Add(label);}
    private void ButtonAt(Control parent,ActionButton button,string name,string text,int x,int y,int width)
    {button.Name=name;button.Text=text;button.AccessibleName=text;button.Font=bodyFont;button.ScaleFactor=scale;button.SetBounds(P(x),P(y),P(width),P(32));parent.Controls.Add(button);}
    private void ComboAt(Control parent,ThemedComboBox box,string name,string accessible,int x,int y,int width)
    {box.Name=name;box.AccessibleName=accessible;box.Font=bodyFont;box.ScaleFactor=scale;box.SetBounds(P(x),P(y),P(width),P(34));parent.Controls.Add(box);}
    private void SegmentAt(Control parent,SegmentedChoice choice,string name,string accessible,int x,int y,int width,int height)
    {choice.Name=name;choice.AccessibleName=accessible;choice.Font=bodyFont;choice.ScaleFactor=scale;choice.SetBounds(P(x),P(y),P(width),P(height));parent.Controls.Add(choice);}
    private void ReadOnlyAt(Control parent,TextBox box,string name,string accessible,int x,int y,int width,int height)
    {box.Name=name;box.AccessibleName=accessible;box.Font=smallFont;box.Multiline=true;box.ReadOnly=true;box.BorderStyle=BorderStyle.None;box.ScrollBars=ScrollBars.Vertical;box.SetBounds(P(x),P(y),P(width),P(height));parent.Controls.Add(box);}
    private void Arrange()
    {
        int right=ClientSize.Width-P(24);
        dismiss.SetBounds(right-P(28),P(22),P(28),P(28));pageChoice.Width=right-P(24);context.Width=right-P(24);
        clearFilters.Left=right-clearFilters.Width;deviceFilter.Width=Math.Max(P(110),clearFilters.Left-P(10)-deviceFilter.Left);
        detailToggle.Left=right-detailToggle.Width;layoutPreview.Width=detailToggle.Left-P(32);resultCount.Width=layoutPreview.Width;
        details.Width=right-P(24);preview.Width=right-P(24);done.Left=right-done.Width;applyButton.Left=done.Left-P(10)-applyButton.Width;cancel.Left=applyButton.Left-P(10)-cancel.Width;
        status.Width=Math.Max(P(60),cancel.Left-status.Left-P(12));
        foreach(var control in new Control[]{themeChoice,monitor,intervalChoice,gpu,permission})control.Width=Math.Max(P(160),right-control.Left);
    }
    private void ConfigureGrid()
    {
        grid.Name="metricGrid";grid.AccessibleName="指标列表，直接修改简称、精度、显示开关和顺序";grid.Dock=DockStyle.Fill;
        grid.Font=bodyFont;grid.AutoGenerateColumns=false;grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;grid.AllowUserToResizeRows=false;
        grid.AllowUserToResizeColumns=false;grid.RowHeadersVisible=false;grid.MultiSelect=false;grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
        grid.EditMode=DataGridViewEditMode.EditOnEnter;grid.BorderStyle=BorderStyle.None;grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;grid.EnableHeadersVisualStyles=false;
        grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;grid.ColumnHeadersHeight=P(32);grid.RowTemplate.Height=P(42);
        grid.DefaultCellStyle.Padding=new Padding(P(6),P(3),P(6),P(3));
        grid.Columns.Add(new DataGridViewCheckBoxColumn{Name="enabled",HeaderText="显示",Width=P(44),SortMode=DataGridViewColumnSortMode.NotSortable});
        grid.Columns["enabled"].HeaderCell.Style.Alignment=DataGridViewContentAlignment.MiddleCenter;
        grid.Columns.Add(new DataGridViewTextBoxColumn{Name="metric",HeaderText="指标 / 设备",ReadOnly=true,AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill,MinimumWidth=P(140),SortMode=DataGridViewColumnSortMode.NotSortable});
        grid.Columns["metric"].DefaultCellStyle.WrapMode=DataGridViewTriState.True;
        grid.Columns.Add(new DataGridViewTextBoxColumn{Name="label",HeaderText="横条简称",Width=P(104),MaxInputLength=24,SortMode=DataGridViewColumnSortMode.NotSortable});
        grid.Columns.Add(new DataGridViewTextBoxColumn{Name="precision",HeaderText="精度",Width=P(90),ReadOnly=true,SortMode=DataGridViewColumnSortMode.NotSortable});
        grid.Columns.Add(new DataGridViewTextBoxColumn{Name="value",HeaderText="显示效果",ReadOnly=true,Width=P(106),SortMode=DataGridViewColumnSortMode.NotSortable});
        grid.Columns["value"].DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleRight;
        foreach(string name in new[]{"up","down"})grid.Columns.Add(new DataGridViewButtonColumn{Name=name,HeaderText=name=="up"?"顺序":"",Text=name=="up"?"上移":"下移",UseColumnTextForButtonValue=true,Width=P(42),FlatStyle=FlatStyle.Flat,SortMode=DataGridViewColumnSortMode.NotSortable});
        grid.CurrentCellDirtyStateChanged+=delegate{if(grid.IsCurrentCellDirty&&(grid.CurrentCell is DataGridViewCheckBoxCell||grid.CurrentCell is DataGridViewComboBoxCell))grid.CommitEdit(DataGridViewDataErrorContexts.Commit);else{formError=null;UpdateStatus();}};
        grid.CellValueChanged+=GridValueChanged;
        grid.CellValidating+=delegate(object sender,DataGridViewCellValidatingEventArgs e){if(e.RowIndex<0||grid.Columns[e.ColumnIndex].Name!="label")return;string label=Convert.ToString(e.FormattedValue);if(label.Length>24||label.Any(char.IsControl)){e.Cancel=true;ShowError("简称最多 24 个字符，不能包含换行或控制字符。");}};
        grid.CellContentClick+=delegate(object sender,DataGridViewCellEventArgs e){if(e.RowIndex<0)return;string name=grid.Columns[e.ColumnIndex].Name;if(name=="up"||name=="down")MoveMetric((string)grid.Rows[e.RowIndex].Tag,name=="up"?-1:1);};
        grid.CellClick+=delegate(object sender,DataGridViewCellEventArgs e){if(e.RowIndex>=0&&grid.Columns[e.ColumnIndex].Name=="precision")OpenPrecision(e.RowIndex);};
        grid.SelectionChanged+=delegate{if(!updating)UpdateDetail();};
        grid.CellPainting+=PaintCell;
        grid.CellMouseEnter+=delegate(object sender,DataGridViewCellEventArgs e){SetHoverRow(e.RowIndex);};
        grid.MouseLeave+=delegate{SetHoverRow(-1);};
        grid.EditingControlShowing+=delegate(object sender,DataGridViewEditingControlShowingEventArgs e){e.Control.BackColor=colors.Surface;e.Control.ForeColor=colors.Ink;e.Control.Font=bodyFont;};
        grid.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Alt&&(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down)){MoveMetric(CurrentId,e.KeyCode==Keys.Up?-1:1);e.Handled=true;e.SuppressKeyPress=true;}};
    }
    private void PaintCell(object sender,DataGridViewCellPaintingEventArgs e)
    {
        if(e.ColumnIndex<0)return;string column=grid.Columns[e.ColumnIndex].Name;
        if(e.RowIndex<0)
        {
            if(column!="up")return;
            using(var brush=new SolidBrush(colors.Background))e.Graphics.FillRectangle(brush,e.CellBounds);
            TextRenderer.DrawText(e.Graphics,"排序",smallFont,e.CellBounds,colors.Muted,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            e.Handled=true;return;
        }
        if(column!="up"&&column!="down"&&column!="precision"&&column!="metric"&&column!="label"&&column!="enabled")return;
        e.PaintBackground(e.ClipBounds,true);e.Paint(e.ClipBounds,DataGridViewPaintParts.Border);
        var bounds=e.CellBounds;var row=grid.Rows[e.RowIndex];
        if(column=="enabled")
        {
            bool on=Convert.ToBoolean(e.Value??false);
            int size=P(14),radius=(int)Math.Round(3*scale);
            var box=new Rectangle(bounds.X+(bounds.Width-size)/2,bounds.Y+(bounds.Height-size)/2,size,size);
            if(on)
            {
                Ui.Fill(e.Graphics,colors.Action,box,radius);
                using(var pen=new Pen(Color.White,1.35f*scale))
                {
                    pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
                    float x=box.X,y=box.Y,s=size/14f;
                    e.Graphics.DrawLines(pen,new[]{new PointF(x+3.5f*s,y+7.6f*s),new PointF(x+6.3f*s,y+10.4f*s),new PointF(x+11.3f*s,y+4.3f*s)});
                }
            }
            else
            {
                Ui.Fill(e.Graphics,colors.Surface,box,radius);
                using(var path=Ui.Round(box,radius))using(var pen=new Pen(Ui.Blend(colors.Line,colors.Muted,0.35f),1f*scale))e.Graphics.DrawPath(pen,path);
            }
            e.Paint(e.ClipBounds,DataGridViewPaintParts.Focus);e.Handled=true;return;
        }
        if(column=="up"||column=="down")
        {
            int order=selectedIds.IndexOf((string)row.Tag);bool enabled=column=="up"?order>0:order>=0&&order<selectedIds.Count-1;
            Ui.Icon(e.Graphics,column,enabled?colors.Ink:colors.Muted,bounds.X+(bounds.Width-P(18))/2,bounds.Y+(bounds.Height-P(18))/2,P(18));
        }
        else if(column=="precision")
        {
            int value=Convert.ToInt32(e.Value);bool duration=Find((string)row.Tag).Unit=="s";
            string text=duration?"时分秒":value<0?"自动":value==0?"整数":value+" 位";
            TextRenderer.DrawText(e.Graphics,text,bodyFont,new Rectangle(bounds.X+P(6),bounds.Y,bounds.Width-P(28),bounds.Height),colors.Ink,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter);
            if(!duration)Ui.Icon(e.Graphics,"down",colors.Muted,bounds.Right-P(22),bounds.Y+(bounds.Height-P(16))/2,P(16));
        }
        else if(column=="metric")
        {
            string[] lines=Convert.ToString(e.Value).Split('\n');
            var title=new Rectangle(bounds.X+P(8),lines.Length>1?bounds.Y+P(4):bounds.Y,bounds.Width-P(16),lines.Length>1?P(20):bounds.Height);
            TextRenderer.DrawText(e.Graphics,lines[0],bodyFont,title,colors.Ink,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            if(lines.Length>1)TextRenderer.DrawText(e.Graphics,lines[1],smallFont,new Rectangle(title.X,bounds.Y+P(24),title.Width,P(15)),colors.Muted,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
        }
        else
        {
            e.PaintContent(e.ClipBounds);
            // The edit affordance follows the current row instead of underlining every label cell.
            if(grid.CurrentRow!=null&&grid.CurrentRow.Index==e.RowIndex)
                using(var pen=new Pen(colors.Line))e.Graphics.DrawLine(pen,bounds.Left+P(6),bounds.Bottom-P(7),bounds.Right-P(8),bounds.Bottom-P(7));
        }
        e.Paint(e.ClipBounds,DataGridViewPaintParts.Focus);e.Handled=true;
    }
    private void SetHoverRow(int index)
    {
        if(index==hoverRow)return;
        int old=hoverRow;hoverRow=index;
        ApplyHover(old);ApplyHover(index);
    }
    private void ApplyHover(int index)
    {
        if(colors==null||index<0||index>=grid.Rows.Count)return;
        var row=grid.Rows[index];
        row.DefaultCellStyle.BackColor=index==hoverRow&&!row.Selected?Ui.Blend(colors.Surface,colors.Hover,0.7f):Color.Empty;
    }
    private static void SelectChoice(ThemedComboBox box,string key)
    {for(int i=0;i<box.Items.Count;i++)if(((Choice)box.Items[i]).Key==key){box.SelectedIndex=i;return;}}
    private string CurrentId{get{return grid.CurrentRow==null?null:(string)grid.CurrentRow.Tag;}}
    private string SelectedKey(ThemedComboBox box){return box.SelectedItem==null?"":((Choice)box.SelectedItem).Key;}
    private string ThemeChoice{get{return Themes[themeChoice.SelectedIndex];}}
    private string AccentChoice{get{return accentChoice.SelectedIndex==1?"Claude":"Apple";}}
    private MetricInfo Find(string id){MetricInfo item;return catalogue.TryGetValue(id,out item)?item:MetricCatalog.Unknown(id);}
    private IEnumerable<MetricInfo> Filtered()
    {
        IEnumerable<MetricInfo> items=scope.SelectedIndex==0?selectedIds.Select(Find):catalogue.Values.Where(m=>scope.SelectedIndex==2||commonIds.Contains(m.Id));
        string query=search.Text.Trim(),group=SelectedKey(groupFilter),device=SelectedKey(deviceFilter);
        return items.Where(m=>(group.Length==0||m.Group==group)&&(device.Length==0||m.DeviceId==device)&&
            (query.Length==0||(m.Name+" "+m.ShortName+" "+draft.StyleFor(m.Id).Label+" "+m.Device+" "+m.Unit).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0));
    }
    private bool FinishEdit(){return grid.EndEdit();}
    private void RebuildGrid()
    {
        if(!initialized||updating||!FinishEdit())return;
        string selected=CurrentId;int oldIndex=grid.CurrentRow==null?0:grid.CurrentRow.Index;
        int top=grid.FirstDisplayedScrollingRowIndex;var items=Filtered().ToArray();
        updating=true;grid.SuspendLayout();grid.Rows.Clear();hoverRow=-1;
        foreach(var metric in items){int index=grid.Rows.Add();grid.Rows[index].Tag=metric.Id;SyncRow(grid.Rows[index],true);}
        if(grid.Rows.Count!=0)
        {
            var chosen=grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r=>(string)r.Tag==selected)??grid.Rows[Math.Min(oldIndex,grid.Rows.Count-1)];
            grid.CurrentCell=chosen.Cells["metric"];if(top>=0)grid.FirstDisplayedScrollingRowIndex=Math.Min(top,grid.Rows.Count-1);
        }
        grid.ResumeLayout();updating=false;
        emptyState.Visible=items.Length==0;
        emptyState.Text=scope.SelectedIndex==0&&selectedIds.Count==0?"还没有显示指标\n选择“常用”或“全部”，勾选需要的指标。":"没有匹配的指标\n试试其他关键词、分类或设备。";
        if(emptyState.Visible)emptyState.BringToFront();
        addResults.Enabled=items.Any(m=>!selectedIds.Contains(m.Id));removeResults.Enabled=items.Any(m=>selectedIds.Contains(m.Id));
        resultCount.Text="已显示 "+selectedIds.Count+" 项 · 当前列表 "+items.Length+" 项 · 行内编辑 · Alt+↑/↓ 排序";
        UpdateDetail();
    }
    private void SyncRow(DataGridViewRow row,bool styles)
    {
        string id=(string)row.Tag;var item=Find(id);var style=draft.StyleFor(id);
        string name=id.StartsWith("lhm:",StringComparison.Ordinal)?item.ShortName+(item.Unit.Length==0?"":" · "+item.Unit):item.Name.Replace("（所选显卡）","").Replace("活动 Ethernet/Wi-Fi ","");
        string title=name+(item.Device.Length==0?"":"\n"+item.Device);
        if(Convert.ToString(row.Cells["metric"].Value)!=title)row.Cells["metric"].Value=title;
        string value=MetricCatalog.Format(item,style);
        if(Convert.ToString(row.Cells["value"].Value)!=value)row.Cells["value"].Value=value;
        row.Cells["metric"].ToolTipText=item.Name+"\n"+item.Device+"\n"+MetricCatalog.SourceOf(item)+"\n"+item.Status;
        row.Cells["value"].ToolTipText=item.Status;
        if(styles)
        {
            row.Cells["enabled"].Value=selectedIds.Contains(id);row.Cells["label"].Value=style.Label.Length==0?item.ShortName:style.Label;
            row.Cells["label"].ToolTipText="直接修改；清空恢复默认："+item.ShortName;
            row.Cells["precision"].Value=style.Decimals;
            row.Cells["precision"].ToolTipText=item.Unit=="s"?"时长固定使用时分秒格式":"只影响显示精度，保留真实单位";
        }
        int order=selectedIds.IndexOf(id);
        row.Cells["up"].ToolTipText=order<0?"先勾选此指标，再调整顺序":"在完整横条顺序中上移一位";
        row.Cells["down"].ToolTipText=order<0?"先勾选此指标，再调整顺序":"在完整横条顺序中下移一位";
        row.Cells["up"].Style.ForeColor=order>0?colors.Ink:colors.Muted;
        row.Cells["down"].Style.ForeColor=order>=0&&order<selectedIds.Count-1?colors.Ink:colors.Muted;
    }
    private void GridValueChanged(object sender,DataGridViewCellEventArgs e)
    {
        if(updating||e.RowIndex<0||e.ColumnIndex<0)return;
        var row=grid.Rows[e.RowIndex];string id=(string)row.Tag;if(id==null)return;
        string column=grid.Columns[e.ColumnIndex].Name;
        if(column=="enabled")
        {
            bool enabled=Convert.ToBoolean(row.Cells[column].Value);
            if(enabled){if(!selectedIds.Contains(id))selectedIds.Add(id);}else selectedIds.Remove(id);
            BeginInvoke((Action)delegate{if(!IsDisposed){RebuildGrid();Changed();}});
        }
        else if(column=="label"||column=="precision")
        {
            var style=draft.StyleFor(id).Copy();
            if(column=="label"){style.Label=Convert.ToString(row.Cells[column].Value).Trim();if(style.Label==Find(id).ShortName)style.Label="";}
            else style.Decimals=Convert.ToInt32(row.Cells[column].Value);
            if(style.Label.Length==0&&style.Decimals==-1)draft.MetricStyles.Remove(id);else draft.MetricStyles[id]=style;
            updating=true;SyncRow(row,false);updating=false;Changed();UpdateDetail();
        }
    }
    private void MoveMetric(string id,int direction)
    {
        if(id==null||!FinishEdit())return;int index=selectedIds.IndexOf(id),next=index+direction;
        if(index<0||next<0||next>=selectedIds.Count)return;
        selectedIds.RemoveAt(index);selectedIds.Insert(next,id);RebuildGrid();
        var row=grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r=>(string)r.Tag==id);if(row!=null)grid.CurrentCell=row.Cells["metric"];
        Changed();
    }
    private void OpenPrecision(int rowIndex)
    {
        string id=(string)grid.Rows[rowIndex].Tag;if(id==null||Find(id).Unit=="s")return;
        int current=Convert.ToInt32(grid.Rows[rowIndex].Cells["precision"].Value);
        var menu=new ChoicePopup(new[]{"自动","整数","1 位小数","2 位小数"},current<0?0:current+1);
        menu.Chosen+=delegate(int choice){grid.Rows[rowIndex].Cells["precision"].Value=choice-1;grid.Focus();};
        var rect=grid.GetCellDisplayRectangle(grid.Columns["precision"].Index,rowIndex,false);
        menu.ShowAt(grid.RectangleToScreen(rect),FindForm(),colors,scale,bodyFont);
    }
    private void ShowSelected(){scope.SelectedIndex=0;search.Text="";groupFilter.SelectedIndex=deviceFilter.SelectedIndex=0;RebuildGrid();}
    private void UpdateDetail()
    {
        resetStyle.Enabled=CurrentId!=null;
        if(!detailPanel.Visible)return;
        if(CurrentId==null){details.Text="选择一行查看指标详情。";return;}
        var item=Find(CurrentId);
        string text=item.Name+" · "+MetricCatalog.Format(item,draft.StyleFor(item.Id))+"\r\n设备："+(item.Device.Length==0?"系统":item.Device)+
            "\r\n来源："+MetricCatalog.SourceOf(item)+"\r\n状态："+item.Status+"\r\nID："+item.Id;
        if(details.Text==text)return;
        int scroll=(int)Native.SendMessage(details.Handle,0xCE,IntPtr.Zero,IntPtr.Zero);details.Text=text;
        Native.SendMessage(details.Handle,0xB6,IntPtr.Zero,new IntPtr(scroll));details.AccessibleDescription=text;
        ScrollToFit(details);
    }
    private void ScrollToFit(TextBox box)
    {
        if(colors==null)return;
        var size=TextRenderer.MeasureText(box.Text,box.Font,new Size(Math.Max(1,box.ClientSize.Width-2),int.MaxValue),
            TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl);
        var wanted=size.Height>box.ClientSize.Height-4?ScrollBars.Vertical:ScrollBars.None;
        if(box.ScrollBars!=wanted){box.ScrollBars=wanted;Native.SetWindowTheme(box.Handle,colors.Dark?"DarkMode_Explorer":null,null);}
    }
    private void ShowPage()
    {
        if(!FinishEdit())return;
        var all=new[]{metricPage,appearancePage,collectionPage};for(int i=0;i<all.Length;i++)all[i].Visible=i==pageChoice.SelectedIndex;
        all[pageChoice.SelectedIndex].BringToFront();
    }
    public void UpdateMetrics(MetricInfo[] metrics,string message,bool isDiscovering)
    {
        lastMessage=message;discovering=isDiscovering;
        if(metrics!=null)
        {
            string definition=string.Join("|",metrics.Select(m=>m.Id+":"+m.Group+":"+m.DeviceId+":"+m.Unit));
            catalogue.Clear();foreach(var item in metrics)catalogue[item.Id]=item;
            if(definition!=lastDefinition)
            {
                lastDefinition=definition;RebuildChoices();RebuildGrid();UpdatePreview();
            }
            else
            {
                updating=true;foreach(DataGridViewRow row in grid.Rows)SyncRow(row,false);updating=false;
                UpdateDetail();
            }
        }
        if(initialized)RefreshPreview();
        UpdateStatus();
    }
    private void RebuildChoices()
    {
        string group=SelectedKey(groupFilter),device=SelectedKey(deviceFilter),gpuId=SelectedKey(gpu);
        groupFilter.Items.Clear();groupFilter.SelectedIndex=-1;groupFilter.Items.Add(new Choice("","全部分类"));
        foreach(string name in catalogue.Values.Select(m=>m.Group).Distinct())groupFilter.Items.Add(new Choice(name,name));
        SelectChoice(groupFilter,group);if(groupFilter.SelectedIndex<0)groupFilter.SelectedIndex=0;
        deviceFilter.Items.Clear();deviceFilter.SelectedIndex=-1;deviceFilter.Items.Add(new Choice("","全部设备"));
        foreach(var item in catalogue.Values.Where(m=>m.DeviceId.Length!=0).GroupBy(m=>m.DeviceId))deviceFilter.Items.Add(new Choice(item.Key,item.First().Device));
        SelectChoice(deviceFilter,device);if(deviceFilter.SelectedIndex<0)deviceFilter.SelectedIndex=0;
        gpu.Items.Clear();gpu.SelectedIndex=-1;gpu.Items.Add(new Choice("","自动选择"));
        foreach(var item in catalogue.Values.Where(m=>m.Group=="GPU"&&m.Id.StartsWith("lhm:",StringComparison.Ordinal)).GroupBy(m=>m.DeviceId))gpu.Items.Add(new Choice(item.Key,item.First().Device));
        SelectChoice(gpu,gpuId);if(gpu.SelectedIndex<0){gpu.Items.Add(new Choice(gpuId,"已保存显卡 · 暂不可用"));gpu.SelectedIndex=gpu.Items.Count-1;}
    }
    public void UpdatePermission(string message){permission.Text=message;permission.AccessibleDescription=message;ScrollToFit(permission);}
    private AppSettings CurrentDraft()
    {
        var next=draft.Copy();next.MetricIds=selectedIds.ToArray();next.Theme=ThemeChoice;next.Accent=AccentChoice;next.IntervalMs=Intervals[intervalChoice.SelectedIndex];
        next.MonitorId=SelectedKey(monitor);next.GpuId=SelectedKey(gpu);return next;
    }
    private bool IsChanged()
    {
        var next=CurrentDraft();return next.Theme!=original.Theme||next.Accent!=original.Accent||next.MonitorId!=original.MonitorId||next.GpuId!=original.GpuId||next.IntervalMs!=original.IntervalMs||
            !next.MetricIds.SequenceEqual(original.MetricIds)||next.MetricStyles.Count!=original.MetricStyles.Count||next.MetricStyles.Any(p=>!original.MetricStyles.ContainsKey(p.Key)||p.Value.Label!=original.MetricStyles[p.Key].Label||p.Value.Decimals!=original.MetricStyles[p.Key].Decimals);
    }
    private void Changed(){formError=null;UpdatePreview();UpdateStatus();}
    private void UpdatePreview()
    {
        if(!initialized)return;
        layoutPreview.Text=selectedIds.Count==0?"请至少选择一项指标":previewLayout==null?"已显示 "+selectedIds.Count+" 项 · 按顺序自动换行":previewLayout(CurrentDraft());
        tips.SetToolTip(layoutPreview,layoutPreview.Text+"\n实际读数变长时，行数可能增加。");
        context.Text=SelectedKey(monitor).Replace(@"\\.\DISPLAY","显示器 ")+" · 顶部停靠 · "+selectedIds.Count+" 项";
        RefreshPreview();
    }
    private void RefreshPreview()
    {
        if(!initialized)return;
        var target=SelectedScreen();
        preview.SetData(CurrentDraft(),target,ScaleFor(target));
        previewCaption.Text=preview.RenderScale>0
            ?"按实际宽度缩放 "+(int)Math.Round(preview.RenderScale*100)+"%；显示当前读数。"
            :"选择指标后显示横条预览。";
        previewCaption.Top=preview.Bottom+P(8);
    }
    private Screen SelectedScreen()
    {
        string key=SelectedKey(monitor);
        foreach(var item in Screen.AllScreens)if(item.DeviceName==key)return item;
        return Screen.AllScreens.FirstOrDefault(s=>s.Primary)??Screen.AllScreens.FirstOrDefault();
    }
    private float ScaleFor(Screen target)
    {
        if(target==null)return scale;
        float known;
        if(screenScales.TryGetValue(target.DeviceName,out known))return known;
        using(var probe=new Form{StartPosition=FormStartPosition.Manual,Location=target.Bounds.Location,Size=new Size(1,1),AutoScaleMode=AutoScaleMode.None,ShowInTaskbar=false,FormBorderStyle=FormBorderStyle.None})
            known=Native.GetDpiForWindow(probe.Handle)/96f;
        screenScales[target.DeviceName]=known;
        return known;
    }
    private void UpdateStatus()
    {
        if(!initialized)return;
        discover.Enabled=!discovering;discover.Text=discovering?"正在发现…":"刷新设备与指标";
        discoveryStatus.Text=discovering?"正在发现设备与传感器…":"指标库 "+catalogue.Count+" 项。连接设备后可在此刷新。";
        bool changed=IsChanged()||grid.IsCurrentCellDirty;applyButton.Enabled=changed&&selectedIds.Count!=0;done.Enabled=selectedIds.Count!=0;
        string label=formError??(changed?"有未应用的更改":"已应用");
        status.Text="● "+label;
        status.ForeColor=formError!=null?colors.Warning:changed?colors.Accent:colors.Muted;
        status.AccessibleDescription=formError??lastMessage;tips.SetToolTip(status,formError??lastMessage);
    }
    private void ShowError(string message){formError=message;UpdateStatus();}
    private void Save(bool close)
    {
        if(!FinishEdit())return;var next=CurrentDraft();
        try
        {
            next.Validate();if(monitor.SelectedItem==null)throw new ArgumentException("请选择已连接的显示器。");
            if(IsChanged()){apply(next);original=next.Copy();draft=next.Copy();}
        }
        catch(ArgumentException error){ShowError(error.Message);return;}
        catch(IOException error){ShowError("无法保存："+error.Message);return;}
        catch(UnauthorizedAccessException error){ShowError("无法写入设置："+error.Message);return;}
        catch(System.ComponentModel.Win32Exception error){ShowError("无法应用："+error.Message);return;}
        catch(InvalidOperationException error){ShowError("无法应用："+error.Message);return;}
        formError=null;UpdateStatus();if(close)Close();
    }
    private void ApplyPalette()
    {
        colors=Palette.For(ThemeChoice,AccentChoice);BackColor=colors.Background;ForeColor=colors.Ink;ApplyColors(this);
        preview.Colors=colors;preview.Invalidate();
        foreach(var control in new Control[]{footer,searchFrame,search,grid,details,emptyState})control.BackColor=colors.Surface;
        // The permission status reads as page text, not as an empty panel when it holds one line.
        permission.BackColor=colors.Background;
        foreach(Control control in footer.Controls)control.BackColor=colors.Surface;
        grid.BackgroundColor=colors.Surface;grid.GridColor=Ui.Blend(colors.Line,colors.Surface,0.35f);
        grid.DefaultCellStyle.BackColor=colors.Surface;grid.DefaultCellStyle.ForeColor=colors.Ink;
        grid.DefaultCellStyle.SelectionBackColor=colors.Hover;grid.DefaultCellStyle.SelectionForeColor=colors.Ink;
        grid.ColumnHeadersDefaultCellStyle.BackColor=colors.Background;grid.ColumnHeadersDefaultCellStyle.ForeColor=colors.Muted;
        grid.ColumnHeadersDefaultCellStyle.Font=smallFont;grid.ColumnHeadersDefaultCellStyle.SelectionBackColor=colors.Background;
        hoverRow=-1;foreach(DataGridViewRow row in grid.Rows)row.DefaultCellStyle.BackColor=Color.Empty;
        // Read-only text uses the native scrollbar; ask uxtheme for the dark variant instead of leaving a white bar in dark mode.
        foreach(var box in new[]{details,permission})Native.SetWindowTheme(box.Handle,colors.Dark?"DarkMode_Explorer":null,null);
        searchHint.BackColor=colors.Surface;searchHint.ForeColor=colors.Muted;
        UpdateStatus();Invalidate(true);
    }
    private void ApplyColors(Control parent)
    {
        foreach(Control control in parent.Controls)
        {
            control.BackColor=colors.Background;control.ForeColor=control is Label&&control.Font==smallFont?colors.Muted:colors.Ink;
            var button=control as ActionButton;if(button!=null)button.Colors=colors;
            var glyph=control as GlyphButton;if(glyph!=null)glyph.Colors=colors;
            var segment=control as SegmentedChoice;if(segment!=null)segment.Colors=colors;
            ApplyColors(control);
        }
    }
    private void DragWindow(object sender,MouseEventArgs e)
    {if(e.Button!=MouseButtons.Left)return;Native.ReleaseCapture();Native.SendMessage(Handle,0xA1,new IntPtr(2),IntPtr.Zero);}
    protected override void WndProc(ref Message message)
    {if(message.Msg==0x1A&&colors!=null&&themeChoice.SelectedIndex==2)ApplyPalette();base.WndProc(ref message);}
    protected override void Dispose(bool disposing)
    {base.Dispose(disposing);if(disposing){tips.Dispose();bodyFont.Dispose();smallFont.Dispose();titleFont.Dispose();}}
    private sealed class Choice
    {public readonly string Key,Caption;public Choice(string key,string caption){Key=key;Caption=caption;}public override string ToString(){return Caption;}}
}
