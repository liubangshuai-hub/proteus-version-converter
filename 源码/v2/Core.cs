// Proteus 8.11–8.17 互转。只处理已识别的单一有效图纸结构。
using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Xml;

[assembly: System.Reflection.AssemblyTitle("Proteus 工程版本转换助手")]
[assembly: System.Reflection.AssemblyVersion("2.2.0.0")]

internal static partial class Convert811
{
    static readonly int[] Targets = {811,812,813,814,815,816,817};
    static int FormatOf(int version)
    {
        switch (version) {
            case 811: return 828;
            case 812:
            case 813: return 830;
            case 814: return 841;
            case 815: return 844;
            case 816:
            case 817: return 847;
            default: throw new InvalidDataException("未支持该版本。");
        }
    }
    static bool Supported(int version,string format)
    {
        return Targets.Contains(version) && (FormatOf(version).ToString()==format || (version==815 && format=="843"));
    }
    const string Xml = "PROJECT.XML", Dsn = "ROOT.DSN", Cdb = "ROOT.CDB", Rails = "SCRIPTS/PWRRAILS.DAT";
    const string Graphs = "GRAPHS.DAT";
    const string EmptyGraphs = "4953495320534348454d415449432046494c451a0000000000";
    static readonly string[] Names = { Rails, Cdb, Dsn, Xml };
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidDataException(reason);
    }

    // 仅读取固定的内部文件名，不把压缩包中的路径解压到本机。
    static Dictionary<string, byte[]> Load(Stream s)
    {
        var data = new Dictionary<string, byte[]>();
        using (var z = new ZipArchive(s, ZipArchiveMode.Read, true))
        {
            bool hasGraphs = z.GetEntry(Graphs) != null;
            Check(z.Entries.Count == Names.Length + (hasGraphs ? 1 : 0) && Names.All(n => z.GetEntry(n) != null),
                "本工具只处理单页原理图。工程含 PCB、其他附加文件或缺少必要文件，已停止转换。");
            foreach (var e in z.Entries)
            {
                string n = e.FullName;
                Check(!data.ContainsKey(n) && (Names.Contains(n) || (hasGraphs && n == Graphs)),
                    "工程内含重复或不支持的文件。");
                if (n == Graphs)
                    Check(e.Length == EmptyGraphs.Length/2, "GRAPHS.DAT 可能含图表数据，为避免丢失已停止转换。");
                Check(e.Length > 0 && e.Length <= (n == Dsn ? 16777216 : n == Cdb ? 4194304 : 262144),
                    "内部文件大小超出支持范围：" + n);
                using (var input = e.Open())
                {
                    var bytes = new byte[(int)e.Length];
                    int pos = 0;
                    while (pos < bytes.Length)
                    {
                        int read = input.Read(bytes, pos, bytes.Length-pos);
                        Check(read > 0, "文件不完整：" + n);
                        pos += read;
                    }
                    Check(input.ReadByte() == -1, "文件长度不一致：" + n);
                    data[n] = bytes;
                }
            }
        }
        return data;
    }

    static int Project(Dictionary<string,byte[]> data,int target,int targetFormat,out int sourceFormat,out string encodingNote)
    {
        string text = Utf8.GetString(data[Xml]);
        var doc = new XmlDocument { XmlResolver = null };
        using (var rd = XmlReader.Create(new StringReader(text),
            new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
            doc.Load(rd);
        var stamp = doc.SelectSingleNode("/PROJECT/TIMESTAMP") as XmlElement;
        Check(stamp != null && doc.SelectNodes("/PROJECT/TIMESTAMP").Count == 1, "找不到唯一的工程版本记录。");
        string rel = stamp.GetAttribute("RELEASE"), ver = stamp.GetAttribute("FILEVER");
        int v;
        Check(int.TryParse(rel, out v) && v >= 800 && v < 1000, "不能识别工程版本。");
        string display = (v / 100) + "." + (v % 100);
        Check(Supported(v,ver) && rel==v.ToString(),
            "未适配 Proteus " + display + " 的格式 " + ver + "。");
        sourceFormat=int.Parse(ver);
        Check(Supported(target,targetFormat.ToString()),"不支持指定的目标格式。");
        Check(doc.SelectNodes("/PROJECT/*").Count == 3 &&
            doc.SelectSingleNode("/PROJECT/VARIANTS[not(*)]") != null &&
            doc.SelectSingleNode("/PROJECT/SCRIPTS[count(*)=1]/STRING[text()='PWRRAILS.DAT']") != null,
            "工程含额外模块、变体或脚本，不能安全转换。");
        // 8.14 起的空图表文件仅含固定的文件头和零记录。任何其他内容都不能丢弃。
        if (data.ContainsKey(Graphs))
        {
            Check(v >= 814 && Match(data[Graphs],0,EmptyGraphs),
                "不能确认 GRAPHS.DAT 为空图表，已停止转换。");
            data.Remove(Graphs);
        }
        var project = doc.DocumentElement;
        string encoding=project.GetAttribute("ENCODING"), mib=project.GetAttribute("ENCODING_MIB");
        encodingNote="";
        if (project.HasAttribute("ENCODING_MIB") || project.HasAttribute("ENCODING"))
        {
            Check(v>=814 && ((encoding=="Windows-936" && mib=="113") ||
                (encoding=="Windows-1252" && mib=="2252") ||
                (encoding=="Windows-65001" && mib=="")),
                "此工程的字符编码未经验证，为避免乱码已停止转换。");
            project.RemoveAttribute("ENCODING_MIB");
            project.RemoveAttribute("ENCODING");
        }
        Check(project.Attributes.Count == 0, "工程含未知项目属性，已停止转换。");
        if (target>=814)
        {
            if (encoding=="")
            {
                encoding="Windows-936"; mib="113";
                encodingNote="源文件无编码声明，按 Windows-936 标注。";
            }
            else encodingNote="保留 "+encoding+" 声明。";
            if(mib!="")project.SetAttribute("ENCODING_MIB",mib);
            project.SetAttribute("ENCODING",encoding);
            data[Graphs]=Enumerable.Range(0,EmptyGraphs.Length/2)
                .Select(i=>Convert.ToByte(EmptyGraphs.Substring(i*2,2),16)).ToArray();
        }
        else if (encoding!="")
            encodingNote="源编码 "+encoding+"，旧格式不带编码声明，请核对文字。";
        stamp.SetAttribute("RELEASE",target.ToString());
        stamp.SetAttribute("FILEVER",targetFormat.ToString());
        var options = new XmlWriterSettings { Encoding = Utf8, Indent = true, IndentChars = " ",
            NewLineChars = "\n", OmitXmlDeclaration = true };
        using (var stream = new MemoryStream())
        {
            using (var writer = XmlWriter.Create(stream,options)) project.WriteTo(writer);
            // 保持与 8.11 原生 PROJECT.XML 相同的声明和空节点格式。
            string body = Utf8.GetString(stream.ToArray()).Replace(" />","/>");
            data[Xml] = Utf8.GetBytes("<?xml version='1.0' encoding='UTF-8' standalone='yes'?>\n"+body+"\n");
        }
        return v;
    }

    static int ReadInt(byte[] data, int offset)
    {
        Check(offset >= 0 && offset <= data.Length - 4, "工程内部记录不完整。");
        return BitConverter.ToInt32(data, offset);
    }
    static void SkipString(byte[] data, ref int pos)
    {
        Check(pos < data.Length && data[pos] < 255 && pos + data[pos] < data.Length, "不支持的元件字段。");
        pos += 1 + data[pos];
    }
    static bool Match(byte[] data, int offset, string hex)
    {
        int size = hex.Length / 2;
        if (offset < 0 || offset > data.Length-size) return false;
        for (int i=0; i<size; i++)
            if (data[offset+i] != Convert.ToByte(hex.Substring(i*2,2), 16)) return false;
        return true;
    }

    static byte[] Database(byte[] db, int source, int target, bool templateFirst, out int units, out Dictionary<int,string> probes)
    {
        bool legacy=source==811;
        Check(ReadInt(db,0)==(legacy?5:7),"元件库格式与源版本不匹配。");
        // 单个 ROOT 页和 Master Sheet。结构不同就停止，不猜测下一条记录的位置。
        Check(templateFirst ? Match(db,4,"01000000010000000000000004524f4f5400000000000100000001000000020000000100000002000000000000000c4d61737465722053686565740a00000000000000020000000300000001000000000a00000000000000") : Match(db, 4, "01000000010000000000000004524f4f540000000000010000000100000002000000010000000300000001000000000a000000000000000200000002000000000000000c4d61737465722053686565740a00000000000000"),
            "元件数据库与已验证的单页结构不同。");
        units = ReadInt(db,92);
        Check(units != 0, "这是一张空图纸，没有可转换的器件。");
        Check(units > 0 && units <= 10000, "器件单元数量超出范围。");
        probes = new Dictionary<int,string>();
        int p = 96;
        for (int i=0; i<units; i++)
        {
            int id = ReadInt(db,p+12);
            p += 16;
            int name = p;
            SkipString(db, ref p);
            int pins = ReadInt(db,p); p += 4;
            Check(pins >= 0 && pins <= 4096, "无法识别器件引脚列表。");
            // 项目八的电压、电流探针也占一条记录，但没有普通器件的引脚。
            if (pins == 0 && db[name] == 9 && db[name+1] == (byte)'P')
            {
                string key = Encoding.ASCII.GetString(db,name+1,9);
                Check(id > 0 && id <= 65535 && key.Skip(1).All(ch => Uri.IsHexDigit(ch)) && !probes.ContainsKey(id),
                    "探针编号无效或重复。");
                // 探针名称和内部编号可以独立分配，按编号与原理图逐一核对实际名称。
                probes.Add(id,key);
            }
            for (int j=0; j<2*pins; j++) SkipString(db, ref p);
            // 引脚列表后为长度字段、可变数据和两个固定字段。原样保留数据。
            int extra = ReadInt(db,p);
            Check(extra >= 0 && extra <= db.Length-p-12, "元件附加数据长度超出范围。");
            p += 12 + extra;
        }
        Check(Match(db, p, legacy?"010000000100000001000000":"0100000001000000000001000000"),
            "不支持此元件数据库的属性结构。");
        int attr=p+(legacy?12:14);
        int count = ReadInt(db,attr), cursor = attr+4;
        Check(count >= 0 && count <= units, "元件属性项数量异常。");
        for (int i=0; i<count; i++)
        {
            cursor += 20;
            for (int j=0; j<4; j++) SkipString(db,ref cursor);
            int len = ReadInt(db, cursor);
            Check(len >= 5 && len <= db.Length-cursor && db[cursor+len-1]==0, "无法识别元件属性记录。");
            cursor += len;
        }
        Check(cursor==db.Length-4 && ReadInt(db,cursor)==0, "数据库含额外信息，已停止转换。");
        // CDB 5 与 7 互转，只增删已校验的属性表保留字段。
        if (legacy==(target==811)) return db;
        int boundary=p+8;
        int from=boundary+(legacy?0:2), to=boundary+(target==811?0:2);
        var result=new byte[db.Length+to-from];
        Buffer.BlockCopy(db,0,result,0,boundary);
        Buffer.BlockCopy(db,from,result,to,db.Length-from);
        result[0]=(byte)(target==811?5:7);
        return result;
    }

    static int Count(string s,string token)
    {
        int n=0, i=0;
        while ((i=s.IndexOf(token,i,StringComparison.Ordinal))>=0) { n++; i+=token.Length; }
        return n;
    }
    static void CheckProbes(string main, byte[] src, int start, Dictionary<int,string> probes)
    {
        var seen = new HashSet<int>();
        foreach (string marker in new[] { "$VPROBE","$IPROBE" })
        {
            int pos=0;
            while ((pos=main.IndexOf(marker,pos,StringComparison.Ordinal))>=0)
            {
                Check(pos>=13 && src[start+pos-1]==marker.Length && src[start+pos-11]==9,
                    "测量探针记录不完整。");
                int id=BitConverter.ToUInt16(src,start+pos-13);
                string key;
                Check(probes.TryGetValue(id,out key) && main.Substring(pos-10,9)==key && seen.Add(id),
                    "测量探针与元件数据库编号不一致。");
                pos+=marker.Length;
            }
        }
        Check(seen.Count==probes.Count, "测量探针数量与元件数据库不一致。");
    }
    static byte[] Drawing(byte[] src,int version,int sourceFormat,int target,int targetFormat,bool templateFirst,int units,Dictionary<int,string> probes,out int wires)
    {
        string s=Encoding.ASCII.GetString(src);
        Check(s.StartsWith("ISIS SCHEMATIC FILE\u001a",StringComparison.Ordinal) &&
            src.Length>=171 && BitConverter.ToUInt16(src,167)==version &&
            BitConverter.ToUInt16(src,169)==sourceFormat,
            "原理图与工程版本不一致。");
        const string header = "ISIS CIRCUIT FILE\u001a";
        int first=s.IndexOf(header,StringComparison.Ordinal), last=s.LastIndexOf(header,StringComparison.Ordinal);
        int sheets=Count(s,header)-1; // 最后一项为 __DEFAULT__ 模板
        Check(first > 260 && last > first && sheets>=1 && sheets<=99,
            "只支持一张有效原理图及已识别的模板。");
        int idx=ReadInt(src,first-4);
        int template=idx+2+17*sheets;
        Check(idx>=last+48 && idx <= src.Length-2 && BitConverter.ToUInt16(src,idx)==sheets+1 &&
            Match(src,template,"020000000b5f5f44454641554c545f5f0000") &&
            ReadInt(src,template+18)==last && src[idx-1]==255, "图纸索引不符合已验证的结构。");
        if(idx!=last+48)
        {
            // 带图框的单页模板。只原样保留，不允许模板混入电路或额外工作页。
            string frame=s.Substring(last,idx-last);
            Check(sheets==1 && templateFirst && frame.IndexOf("OBJECT DATA\0",StringComparison.Ordinal)==35 &&
                frame.Contains("TEMPLATE\0") && !new[]{"COMPONENT ID\0","PROPERTIES\0","WIRE\0","$VPROBE","$IPROBE"}
                    .Any(x=>frame.Contains(x)), "图框包含电路或未知记录，已停止转换。");
        }
        // 仅接受与空模板逐字节一致的附页，保持原索引和地址。
        int mainEnd=last-(sheets-1)*48;
        Check(mainEnd > first && src[mainEnd-1]==255, "主图边界异常。");
        for (int i=0; i<sheets; i++)
        {
            int entry=idx+2+17*i;
            int actual=ReadInt(src,entry+13);
            Check(ReadInt(src,entry)==3+i && src[entry+4]==6 &&
                s.Substring(entry+5,6)=="CCT"+i.ToString("D3") && Match(src,entry+11,version==811 || templateFirst ? "0000" : "0200"),
                "主图或附页的索引格式不受支持。");
            if (i==0) Check(actual==first,"主图地址异常。");
            else Check(actual==mainEnd+48*(i-1) &&
                String.CompareOrdinal(s,actual,header,0,header.Length)==0 &&
                Enumerable.Range(0,48).All(k=>src[actual+k]==src[last+k]),
                "附页含内容或结构未知，已停止转换以保留所有图纸。");
        }
        string main=s.Substring(first,mainEnd-first);
        CheckProbes(main,src,first,probes);
        Check(Count(main,"COMPONENT ID\0")==units-probes.Count && Count(main,"PROPERTIES\0")==units,
            "原理图与元件数据库的器件数量不一致。");
        wires=Count(main,"WIRE\0");
        byte[] result=(byte[])src.Clone();
        BitConverter.GetBytes((ushort)target).CopyTo(result,167);
        BitConverter.GetBytes((ushort)targetFormat).CopyTo(result,169);
        for (int i=0; i<sheets; i++) result[idx+13+17*i]=(byte)(target==811 || templateFirst?0:2);
        return result;
    }

}
