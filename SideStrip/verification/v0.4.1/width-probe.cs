using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
internal static class WidthProbe
{
    [STAThread]
    private static void Main(string[] args)
    {
        if(!Native.SetProcessDpiAwarenessContext(new IntPtr(-4)))throw new Exception("PMv2 failed");
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        var screen=Screen.AllScreens.First(s=>!s.Primary);
        using(var probe=new Form{StartPosition=FormStartPosition.Manual,Location=screen.Bounds.Location,Size=new Size(1,1),AutoScaleMode=AutoScaleMode.None,FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=false})
        {
            uint dpi=Native.GetDpiForWindow(probe.Handle);float scale=dpi/96f;
            using(var g=Graphics.FromHwnd(probe.Handle))
            using(var label=new Font("Microsoft YaHei UI",11*scale,FontStyle.Regular,GraphicsUnit.Pixel))
            using(var value=new Font("Segoe UI",13.5f*scale,FontStyle.Regular,GraphicsUnit.Pixel))
            using(var unit=new Font("Segoe UI",11*scale,FontStyle.Regular,GraphicsUnit.Pixel))
            {
                var rows=new List<object>();int baseline=0,integerOnly=0,paddingOnly=0,splitSum=0,dcBaseline=0,dcCompact=0,dcSplit=0;
                var data=new[]{new[]{"cpu.usage","CPU","100.0%","100","%"},new[]{"cpu.temperature","CPU温","−100°C","−100","°C"},new[]{"gpu.usage","GPU","100.0%","100","%"},new[]{"gpu.temperature","GPU温","−100°C","−100","°C"},new[]{"memory.used","内存","99999.9 GiB","99999.9","GiB"},new[]{"network.download","下载","1023.9 MiB/s","1023.9","MiB/s"},new[]{"network.upload","上传","1023.9 MiB/s","1023.9","MiB/s"}};
                foreach(var item in data)
                {
                    int name=Measure(item[1],label),reserve=Measure(item[2],value),number=Measure(item[3],value),suffix=Measure(item[4],unit);
                    int old=name+reserve+(int)Math.Ceiling(14*scale);
                    string revised=item[2]=="100.0%"?"100%":item[2];
                    int compactInteger=name+Measure(revised,value)+(int)Math.Ceiling(14*scale);
                    int compactPadding=name+Measure(revised,value)+(int)Math.Ceiling(10*scale);
                    int split=name+number+suffix+(int)Math.Round(2*scale)+(int)Math.Ceiling(10*scale);
                    int dcName=Measure(g,item[1],label),dcReserve=Measure(g,item[2],value),dcNumber=Measure(g,item[3],value),dcSuffix=Measure(g,item[4],unit);
                    int dcOld=dcName+dcReserve+(int)Math.Ceiling(14*scale);
                    int dcSmall=dcName+Measure(g,revised,value)+(int)Math.Ceiling(10*scale);
                    int dcSeparated=dcName+dcNumber+dcSuffix+(int)Math.Round(2*scale)+(int)Math.Ceiling(10*scale);
                    rows.Add(new{id=item[0],label=item[1],reserve=item[2],namePx=name,reservePx=reserve,paddingPx=(int)Math.Ceiling(14*scale),baselinePx=old,splitPx=split,dcNamePx=dcName,dcReservePx=dcReserve,dcBaselinePx=dcOld,dcCompactPx=dcSmall,dcSplitPx=dcSeparated});
                    baseline+=old;integerOnly+=compactInteger;paddingOnly+=compactPadding;splitSum+=split;dcBaseline+=dcOld;dcCompact+=dcSmall;dcSplit+=dcSeparated;
                }
                int firstRow=screen.Bounds.Width-2*(int)Math.Round(8*scale)-(int)Math.Round(68*scale);
                int boundMemory=Measure("88.8 GiB",value),dcBoundMemory=Measure(g,"88.8 GiB",value); int totalBound10=paddingOnly-Measure("99999.9 GiB",value)+boundMemory,totalBound8=totalBound10-7*((int)Math.Ceiling(10*scale)-(int)Math.Ceiling(8*scale)); int dcBound10=dcCompact-Measure(g,"99999.9 GiB",value)+dcBoundMemory; var samples=new[]{"88.8 GiB","31.8 GiB","100%","100.0%","−100°C","-100°C","99999.9 GiB","1023.9 MiB/s","1024.0 MiB/s","1024.0 KiB/s","999.9 GiB/s","999999.9 GiB","9.99E+8 GiB"}.Select(s=>new{text=s,pixels=Measure(s,value),dcPixels=Measure(g,s,value)}).ToArray();
                string json=new JavaScriptSerializer().Serialize(new{dpi=dpi,scale=scale,monitor=screen.DeviceName,screenWidth=screen.Bounds.Width,graphicsDpi=g.DpiX,labelFont=label.Name,valueFont=value.Name,unitFont=unit.Name,firstRowPx=firstRow,baselinePx=baseline,integerReserveOnlyPx=integerOnly,integerReserveAndPadding10Px=paddingOnly,splitUnit11AndPadding10Px=splitSum,dcBaselinePx=dcBaseline,dcIntegerAndPadding10Px=dcCompact,dcSplitUnit11AndPadding10Px=dcSplit,boundedMemoryReservePx=boundMemory,boundedMemoryPadding10Px=totalBound10,boundedMemoryPadding8Px=totalBound8,dcBoundedMemoryPadding10Px=dcBound10,rows=rows,samples=samples});
                File.WriteAllText(args[0],json,new UTF8Encoding(false));Console.WriteLine(json);
            }
        }
    }
    private static int Measure(string text,Font font){return TextRenderer.MeasureText(text,font,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width;}
    private static int Measure(Graphics g,string text,Font font){return TextRenderer.MeasureText(g,text,font,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width;}
}