using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Drawing;
using System.Diagnostics;
using System.Threading.Tasks;
internal static partial class Convert811 {
 class Desk:Form{
  List<Job> jobs=new List<Job>();
  ListView list=new ListView();
  ComboBox target=new ComboBox();
  Label note=new Label(),info=new Label(),total=new Label();
  Button run,report;
  string log="";
  bool busy;
  Color ink=Color.FromArgb(24,45,68),accent=Color.FromArgb(0,111,99);
  Label TextAt(string s,int x,int y,int width,int height,float size,bool bold=false){
   var l=new Label{Text=s,Location=new Point(x,y),Size=new Size(width,height),Font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular),ForeColor=ink,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false};Controls.Add(l);return l;
  }
  Button Btn(string s,int x,int y,int w,bool active,EventHandler cb){
   var b=new Button{Text=s,Location=new Point(x,y),Size=new Size(w,38),FlatStyle=FlatStyle.Flat,BackColor=active?accent:Color.White,ForeColor=active?Color.White:ink,Cursor=Cursors.Hand};
   b.FlatAppearance.BorderSize=active?0:1;b.FlatAppearance.BorderColor=Color.FromArgb(201,213,222);b.Click+=cb;Controls.Add(b);return b;
  }
  public Desk(string[] files){
   Text="Proteus 工程版本转换助手   2.2";Font=new Font("Microsoft YaHei UI",10);AutoScaleMode=AutoScaleMode.None;
   BackColor=Color.FromArgb(242,246,249);ClientSize=new Size(1000,642);MinimumSize=new Size(1016,610);StartPosition=FormStartPosition.CenterScreen;
   TextAt("Proteus  工程版本转换助手",24,14,570,43,18,true);
   var installed=TextAt("本机   "+Detect(),26,59,590,24,9);installed.ForeColor=Color.SlateGray;
   TextAt("目标版本",642,24,84,32,10,true);
   target.SetBounds(730,26,240,32);target.DropDownStyle=ComboBoxStyle.DropDownList;
   foreach(int t in Targets)target.Items.Add("Proteus "+Ver(t)+(t==811?"   默认":"   实验性"));
   Controls.Add(target);
   Btn("＋ 添加工程",26,104,130,true,(s,e)=>{using(var fd=new OpenFileDialog{Multiselect=true,Filter="Proteus 工程|*.pdsprj",RestoreDirectory=true})if(fd.ShowDialog()==DialogResult.OK)AddFiles(fd.FileNames);});
   Btn("添加文件夹",166,104,118,false,(s,e)=>{using(var fd=new FolderBrowserDialog{Description="选择目录，仅添加本层工程",ShowNewFolderButton=false})if(fd.ShowDialog()==DialogResult.OK)AddFiles(new[]{fd.SelectedPath});});
   Btn("移除选中",294,104,105,false,(s,e)=>{foreach(ListViewItem row in list.SelectedItems.Cast<ListViewItem>().ToArray()){jobs.Remove((Job)row.Tag);list.Items.Remove(row);}RefreshQueue();});
   Btn("清空列表",409,104,105,false,(s,e)=>{jobs.Clear();list.Items.Clear();RefreshQueue();});
   total=TextAt("",535,104,435,38,10,true);total.TextAlign=ContentAlignment.MiddleRight;
   list.SetBounds(26,160,944,300);list.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
   list.View=View.Details;list.FullRowSelect=true;list.HideSelection=false;list.BorderStyle=BorderStyle.FixedSingle;list.ForeColor=ink;list.HeaderStyle=ColumnHeaderStyle.Nonclickable;
   list.SmallImageList=new ImageList{ImageSize=new Size(1,30)};
   string[] headings={"工程文件","源版本","格式","转换方向","器件 / 探针 / 导线","状态","说明"};int[] widths={218,72,56,106,152,88,225};
   for(int i=0;i<headings.Length;i++)list.Columns.Add(headings[i],widths[i]);
   list.SelectedIndexChanged+=(s,e)=>Details();list.DoubleClick+=(s,e)=>{if(list.SelectedItems.Count==1){var j=(Job)list.SelectedItems[0].Tag;Open(Path.GetDirectoryName(j.output.Length>0?j.output:j.file));}};
   Controls.Add(list);AllowDrop=list.AllowDrop=true;
   foreach(Control c in new Control[]{this,list}){
    c.DragEnter+=(s,e)=>{if(!busy && e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
    c.DragDrop+=(s,e)=>{if(!busy)AddFiles((string[])e.Data.GetData(DataFormats.FileDrop));};
   }
   info=TextAt("",26,465,940,58,9);info.Anchor=AnchorStyles.Left|AnchorStyles.Bottom|AnchorStyles.Right;
   note=TextAt("",26,524,940,30,10,true);note.Anchor=info.Anchor;
   report=Btn("查看报告",26,575,115,false,(s,e)=>Open(log));report.Enabled=false;
   var logs=Btn("历史报告",151,575,115,false,(s,e)=>{string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ProteusConverter","Reports");Directory.CreateDirectory(dir);Open(dir);});
   report.Anchor=logs.Anchor=AnchorStyles.Left|AnchorStyles.Bottom;
   run=Btn("开始转换",790,575,180,true,Start);run.Anchor=AnchorStyles.Bottom|AnchorStyles.Right;
   target.SelectedIndexChanged+=(s,e)=>{
    int t=Targets[target.SelectedIndex];
    note.Text=t==811?"可将 8.12 至 8.17 降至 8.11。转换前自动备份，已是目标版本的工程会跳过。":
     "目标 "+Ver(t)+"（格式 "+FormatOf(t)+"）   ·   "+(t==817?"低版本升版":"低版本升版，高版本降版")+"，同版跳过。实验性输出，请用目标版本打开核对。";
    note.ForeColor=t==811?accent:Color.SaddleBrown;
    // 切换目标时重新读取源文件，清除上一批结果，避免误开旧副本。
    var paths=jobs.Select(j=>j.file).ToArray();
    jobs.Clear();list.Items.Clear();AddFiles(paths);
   };
   target.SelectedIndex=0;
   FormClosing+=(s,e)=>{if(busy)e.Cancel=true;};AddFiles(files);
  }
  void Open(string file){try{Process.Start(new ProcessStartInfo(file){UseShellExecute=true});}catch(Exception e){MessageBox.Show(e.Message);}}
  void Details(){
   if(list.SelectedItems.Count==0){info.Text="可拖入多个 .pdsprj 文件或文件夹。双击列表项打开所在目录。";return;}
   var j=(Job)list.SelectedItems[0].Tag;info.Text=(j.output.Length>0?j.output:j.file)+"\r\n"+j.detail;
  }
  string Route(Job j,int t){
   string dir=j.Direction(t);
   return dir=="同版"?"同版跳过":dir=="不支持"?dir:dir+" → "+Ver(t);
  }
  void RefreshQueue(){
   int t=Targets[target.SelectedIndex];
   total.Text=jobs.Count==0?"8.11 至 8.17   ·   七个版本互转":
    "共 "+jobs.Count+" 个   ·   升版 "+jobs.Count(j=>j.Direction(t)=="升版")+"   降版 "+jobs.Count(j=>j.Direction(t)=="降版")+"   同版 "+jobs.Count(j=>j.Direction(t)=="同版");
   run.Enabled=jobs.Count>0;Details();
  }
  void AddFiles(string[] files){
   foreach(var item in files)try{
    foreach(string file in Directory.Exists(item)?Directory.GetFiles(item,"*.pdsprj"):new[]{item}){
     if(!file.EndsWith(".pdsprj",StringComparison.OrdinalIgnoreCase)||jobs.Any(j=>string.Equals(j.file,Path.GetFullPath(file),StringComparison.OrdinalIgnoreCase)))continue;
     var a=new Job(file);jobs.Add(a);list.Items.Add(new ListViewItem(new[]{Path.GetFileName(file),a.version,a.format,Route(a,Targets[target.SelectedIndex]),"",a.status,a.detail}){Tag=a});
    }
   }catch(Exception ex){MessageBox.Show(ex.Message);}
   RefreshQueue();
  }
  async void Start(object sender,EventArgs ev){
   int t=Targets[target.SelectedIndex];
   if(t!=811 && MessageBox.Show("尚未在 Proteus "+Ver(t)+" 中实际打开验证。"+(t>=814?"\r\n保留已识别的编码，缺少声明时按 Windows-936 标注。":"\r\n旧格式不含编码声明，请核对文字。")+"\r\n将备份原件并生成实验副本，是否继续？",Text,MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
   busy=true;foreach(Control c in Controls)if(c is Button || c==target)c.Enabled=false;
   var arr=jobs.ToArray();run.Text="正在转换…";
   try{
    log=await Task.Run(()=>Batch(arr,t,i=>Invoke(new Action(()=>{
     var row=list.Items[i-1];var j=arr[i-1];row.SubItems[1].Text=j.version;row.SubItems[2].Text=j.format;row.SubItems[3].Text=Route(j,t);row.SubItems[4].Text=j.counts;row.SubItems[5].Text=j.status;row.SubItems[6].Text=j.detail;row.ForeColor=j.status=="已完成"?accent:j.status=="失败"?Color.Firebrick:Color.SaddleBrown;row.EnsureVisible();total.Text=i+" / "+arr.Length;Details();
    }))));
    total.Text=Summary(arr);info.Text="报告已保存到 "+log+"\r\n双击项目打开目录。备份位于源文件旁的 Proteus备份 文件夹。";
   }catch(Exception ex){MessageBox.Show(ex.Message);}
   finally{busy=false;foreach(Control c in Controls)if(c is Button || c==target)c.Enabled=true;run.Text="开始转换";report.Enabled=File.Exists(log);}
  }
 }
}
