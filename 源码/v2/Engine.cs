using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Win32;
using System.Windows.Forms;
using System.Drawing;
using System.Threading.Tasks;
internal static partial class Convert811 {
 static string Ver(int v){return v/100+"."+(v%100);}
 static string Detect(){
  var paths=new List<string>();
  try{string key=Registry.ClassesRoot.OpenSubKey(".pdsprj").GetValue("") as string;
  var cmd=(string)Registry.ClassesRoot.OpenSubKey(key+@"\shell\open\command").GetValue("");
  paths.Add(cmd.Split('"').First(x=>x.Trim().EndsWith("PDS.EXE",StringComparison.OrdinalIgnoreCase)).Trim());}catch{}
  foreach(var drive in DriveInfo.GetDrives().Where(x=>x.DriveType==DriveType.Fixed))
   foreach(string prefix in new[]{"",@"Program Files\",@"Program Files (x86)\",@"Program Files\Labcenter Electronics\",@"Program Files (x86)\Labcenter Electronics\"})
   foreach(var n in new[]{"8","9"}) paths.Add(drive.Name+prefix+"Proteus "+n+@" Professional\BIN\PDS.EXE");
  var found=new List<string>();
  foreach(var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))try{if(File.Exists(path))found.Add(FileVersionInfo.GetVersionInfo(path).FileVersion+"  ·  "+path);}catch{}
  return found.Count==0?"未检测到本机安装，可离线处理":string.Join("   /   ",found.ToArray());
 }
 static int VersionOf(Stream input,out string format){
  using(var z=new ZipArchive(input,ZipArchiveMode.Read,true)){
   var e=z.GetEntry(Xml);Check(e!=null && e.Length<=262144,"缺少有效的 PROJECT.XML");
   var doc=new XmlDocument{XmlResolver=null};
   using(var r=XmlReader.Create(e.Open(),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,MaxCharactersInDocument=262144,CloseInput=true}))doc.Load(r);
   var t=doc.SelectSingleNode("/PROJECT/TIMESTAMP") as XmlElement;
   Check(t!=null,"未找到版本");format=t.GetAttribute("FILEVER");return int.Parse(t.GetAttribute("RELEASE"));
  }
 }
 // Transform replaces dictionary entries, never mutates the source byte arrays.
 static string Transform(Dictionary<string,byte[]> data,int source,int target,int targetFormat,out string encodingNote){
  int sourceFormat;
  Check(Project(data,target,targetFormat,out sourceFormat,out encodingNote)==source,"源版本记录不一致。");
  int units,wires;Dictionary<int,string> probes;
  bool templateFirst=ReadInt(data[Cdb],42)==2;
  data[Cdb]=Database(data[Cdb],source,target,templateFirst,out units,out probes);
  data[Dsn]=Drawing(data[Dsn],source,sourceFormat,target,targetFormat,templateFirst,units,probes,out wires);
  return (units-probes.Count)+" / "+probes.Count+" / "+wires;
 }
 static void Verify(Stream stream,Dictionary<string,byte[]> original,Dictionary<string,byte[]> expected,int source,int target,string counts){
  stream.Position=0;string fmt;
  Check(VersionOf(stream,out fmt)==target && fmt==FormatOf(target).ToString(),"输出版本不匹配。");
  stream.Position=0;var read=Load(stream);
  Check(read.Count==expected.Count,"回读文件数量不一致。");
  foreach(var pair in expected)Check(read.ContainsKey(pair.Key) && read[pair.Key].SequenceEqual(pair.Value),"回读失败 "+pair.Key);
  var orig=original[Dsn];var after=read[Dsn];
  int start=Encoding.ASCII.GetString(orig).IndexOf("ISIS CIRCUIT FILE\u001a",StringComparison.Ordinal);
  int index=ReadInt(orig,start-4);
  Check(after.Length==orig.Length,"图纸长度异常。");
  for(int i=0;i<orig.Length;i++)if(orig[i]!=after[i])
   Check(i==167 || i==169 || (i>=index+13 && i<index+13+17*(orig[index]-1) &&
      (i-index-13)%17==0 && (orig[i]==2 && after[i]==0 || orig[i]==0 && after[i]==2)),
      "图纸数据变化，已拦截。");
  // 独立重读输出的目标结构，内存中反向转换，逐字节核对图纸、元件库和电源配置。
  string ignored;
  Check(Transform(read,target,source,BitConverter.ToUInt16(orig,169),out ignored)==counts,"器件、探针或导线记录数异常。");
  foreach(var name in new[]{Dsn,Cdb,Rails})
   Check(original[name].SequenceEqual(read[name]),"往返核对失败 "+name);
 }
 class Job{
  public int release;
  public string file,version="",format="",status="待处理",detail="",backup="",output="",counts="";
  public Job(string f){file=Path.GetFullPath(f);try{using(var s=File.OpenRead(file))release=VersionOf(s,out format);version=Ver(release);}catch(Exception e){status="读取失败";detail=e.Message;}}
  public string Direction(int t){
   if(!Supported(release,format))return "不支持";
   return release==t?"同版":release<t?"升版":"降版";
  }
  public void ProcessOne(int target,string id){
   output=backup=counts=detail="";status="失败";string tmp=null;
   try{
    Check(file.EndsWith(".pdsprj",StringComparison.OrdinalIgnoreCase),"仅处理 .pdsprj 文件");
    string dir=Path.GetDirectoryName(file);
    Dictionary<string,byte[]> data;
    using(var input=File.OpenRead(file)){
     release=VersionOf(input,out format);version=Ver(release);
     Check(Targets.Contains(target),"不支持此目标版本。");
     if(!Supported(release,format) || release==target){
      status="跳过";detail=!Supported(release,format)?"尚不支持该源版本或格式":"已是目标版本";return;}
     input.Position=0;data=Load(input);
     string folder=Path.Combine(dir,"Proteus备份",id);Directory.CreateDirectory(folder);
     string b=Path.Combine(folder,Path.GetFileName(file));input.Position=0;
     using(var dest=new FileStream(b,FileMode.CreateNew,FileAccess.Write,FileShare.None))input.CopyTo(dest);
     backup=b;
    }
    var original=new Dictionary<string,byte[]>(data);
    string encodingNote;
    counts=Transform(data,release,target,FormatOf(target),out encodingNote);
    string stem=Path.Combine(dir,Path.GetFileNameWithoutExtension(file)+"_Proteus"+Ver(target));
    string candidate=Path.Combine(dir,"."+Guid.NewGuid().ToString("N")+".tmp");
    using(var stream=new FileStream(candidate,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
     tmp=candidate; using(var z=new ZipArchive(stream,ZipArchiveMode.Create,true))
      foreach(var pair in data)using(var s=z.CreateEntry(pair.Key,CompressionLevel.Optimal).Open())s.Write(pair.Value,0,pair.Value.Length);
     stream.Flush(true);Verify(stream,original,data,release,target,counts);
    }
    string destName=stem+".pdsprj";for(int k=2;File.Exists(destName);k++)destName=stem+"_"+k+".pdsprj";
    File.Move(tmp,destName);tmp=null;output=destName;status=target==811?"已完成":"实验输出";
    detail=Direction(target)+"至 "+Ver(target)+"，图纸、元件库和电源配置往返一致。"+
      encodingNote+(target!=811?"请用目标版本打开核对。":"")+"未运行仿真。";
   }catch(Exception e){detail=e.Message;}finally{if(tmp!=null)try{File.Delete(tmp);}catch{}}
  }
 }
 static string Batch(Job[] jobs,int target,Action<int> update){
  string id=DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6);
  string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ProteusConverter","Reports");
  Directory.CreateDirectory(folder);string path=Path.Combine(folder,id+".txt");
  using(var log=new StreamWriter(path,false,new UTF8Encoding(true))){
   log.AutoFlush=true;log.WriteLine("Proteus 工程互转报告   2.2   "+DateTime.Now+"\r\n本机  "+Detect()+"\r\n目标  "+Ver(target)+"   格式 "+FormatOf(target)+(target==811?"":"（实验性，未在目标软件中验证）")+"\r\n核对范围  回读输出并反向转换，逐字节核对原理图、元件库和电源配置，不包含仿真测试。");
   int i=0;foreach(var j in jobs){j.ProcessOne(target,id);log.WriteLine("\r\n["+j.status+"]  "+j.file+"\r\n源版本  "+j.version+"   格式 "+j.format+"\r\n器件 / 探针 / 导线  "+j.counts+"\r\n备份  "+j.backup+"\r\n输出  "+j.output+"\r\n说明  "+j.detail);update(++i);}
   log.WriteLine("\r\n"+Summary(jobs));
  }return path;
 }
 static string Summary(Job[] jobs){return "生成 "+jobs.Count(j=>j.output.Length>0)+"  ·  跳过 "+jobs.Count(j=>j.status=="跳过")+"  ·  失败 "+jobs.Count(j=>j.status=="失败");}
 [STAThread]public static int Main(string[] args){
  if(args.Length>0 && (args[0]=="--batch" || Targets.Any(t=>args[0]=="--batch"+t))){
   var output=new StreamWriter(Console.OpenStandardOutput(),Utf8){AutoFlush=true};
   try{var jobs=args.Skip(1).Select(x=>new Job(x)).ToArray();Check(jobs.Length>0,"请指定工程");
    output.WriteLine(Batch(jobs,args[0]=="--batch"?811:int.Parse(args[0].Substring(7)),i=>output.WriteLine(jobs[i-1].status+" "+jobs[i-1].output+" "+jobs[i-1].detail)));
    return jobs.All(j=>j.output.Length>0)?0:1;
   }catch(Exception e){output.WriteLine(e.Message);return 1;}
  }
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new Desk(args));return 0;
 }
}
