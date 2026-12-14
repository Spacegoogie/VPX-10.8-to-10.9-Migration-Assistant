using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using System.Security.Cryptography;

[ComImport, Guid("0000000B-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Storage {
 void CreateStream();
 void OpenStream([MarshalAs(UnmanagedType.LPWStr)]string name,IntPtr reserved,uint mode,uint zero,out IStream stm);
 void CreateStorage();
 void OpenStorage([MarshalAs(UnmanagedType.LPWStr)]string name,IntPtr prior,uint mode,IntPtr exclude,uint zero,out Storage storage);
}
public class Reader {
 [DllImport("ole32.dll",CharSet=CharSet.Unicode,PreserveSig=false)]
 static extern void StgOpenStorage(string path,IntPtr prior,uint mode,IntPtr exclude,uint zero,out Storage storage);
 public static string Script(string path){
  Storage root=null,game=null;IStream stm=null;
  try {
   StgOpenStorage(path,IntPtr.Zero,32,IntPtr.Zero,0,out root);
   root.OpenStorage("GameStg",IntPtr.Zero,16,IntPtr.Zero,0,out game);
   game.OpenStream("GameData",IntPtr.Zero,16,0,out stm);
   System.Runtime.InteropServices.ComTypes.STATSTG stat;stm.Stat(out stat,1);
   if(stat.cbSize<12||stat.cbSize>67108864)throw new Exception("Unsupported GameData size");
   byte[] b=new byte[(int)stat.cbSize];stm.Read(b,b.Length,IntPtr.Zero);
   for(int i=0;i<=b.Length-12;i++){
    if(b[i]!=4||BitConverter.ToInt32(b,i)!=4||BitConverter.ToInt32(b,i+4)!=0x45444F43)continue;
    int size=BitConverter.ToInt32(b,i+8);
    if(size>0&&size<=b.Length-i-12)return Encoding.Default.GetString(b,i+12,size);
   }
   throw new Exception("Embedded script unavailable");
  } finally {foreach(object obj in new object[]{stm,game,root})if(obj!=null)Marshal.ReleaseComObject(obj);}
 }
}

public class Item {
 public string Kind,From,To,Value;
 public long Size;
}
public class Plan {
 public string Name,Id="",Rom="",Folder;
 public List<Item> Ops=new List<Item>();
 public List<string> Notes=new List<string>();
 public int Kept; public DateTime Created;
 public long Bytes {get{return Ops.Sum(o=>o.Size);}}
 public string Status {get{return Notes.Count>0?"Review":Ops.Count==0?"Current":Ops.All(x=>x.Kind=="Folder")?"Folders":"Ready";}}
 public void Warn(string s){if(!Notes.Contains(s))Notes.Add(s);}
}
public class Engine {
 public string Tables,Shared,Music;
 public List<Plan> Plans=new List<Plan>();
 public List<string> Messages=new List<string>();
 public static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
 Dictionary<string,string> mapping=new Dictionary<string,string>(CI);
 static string J(params string[] s){return Path.Combine(s);}
 static bool Valid(string s){return Regex.IsMatch(s,@"^[a-zA-Z0-9_-][a-zA-Z0-9_.-]{0,95}$")&&!s.EndsWith(".")&&!Regex.IsMatch(s,@"(?i)^(con|prn|aux|nul|com\d|lpt\d)(\.|$)");}
 public static bool Safe(string path){
  for(string p=Path.GetFullPath(path);p!=null;p=Path.GetDirectoryName(p)){
   try{if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return false;}
   catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
  }return true;
 }
 public Engine(string tables,string shared,string music){
  Tables=Path.GetFullPath(tables);Shared=Path.GetFullPath(shared);Music=music;
  if(String.IsNullOrWhiteSpace(tables)||String.IsNullOrWhiteSpace(shared))throw new Exception("Choose both folders.");if(!Directory.Exists(Tables)||!Directory.Exists(Shared)||!Directory.Exists(J(Shared,"roms")))throw new Exception("Select your Tables folder and the shared emulator folder containing roms.");
  if(!Safe(Tables)||!Safe(Shared)||CI.Equals(Tables,Shared))throw new Exception("Use separate physical folders without junctions.");
  foreach(string f in new[]{J(Shared,"VPMAlias.txt"),J(Shared,"alias.txt"),J(Shared,"..","VPMAlias.txt")}.Distinct(CI)){
   if(!File.Exists(f)||!Safe(f))continue;
   foreach(string line in File.ReadLines(f)){
    string t=line.Trim();if(t==""||t.StartsWith("'")||t.StartsWith("#")||t.StartsWith(";"))continue;
    string[] v=t.Split(',').Select(x=>x.Trim()).ToArray();
    if(!Valid(v[0])){Messages.Add("Inspect "+f+" invalid entry");continue;}
    if(v.Length!=2||!Valid(v[1])||(mapping.ContainsKey(v[0])&&!CI.Equals(mapping[v[0]],v[1]))){
     mapping[v[0]]="";Messages.Add("Invalid or conflicting alias: "+v[0]);continue;
    }mapping[v[0]]=v[1];
   }
  }
 }
 public void Scan(Action<string> show){
  Plans.Clear();
  foreach(string f in Directory.GetFiles(Tables,"*.vpx"))Messages.Add("Loose table skipped. Give it a separate folder: "+Path.GetFileName(f));
  foreach(string d in Directory.GetDirectories(Tables).OrderBy(x=>x)){
   try{
    if(!Safe(d)){Messages.Add("Link skipped: "+d);continue;}
    var files=Directory.GetFiles(d,"*.vpx").Where(x=>CI.Equals(Path.GetExtension(x),".vpx")).ToArray();
    if(files.Length==0)continue;
    Plan p=new Plan{Name=Path.GetFileName(d),Folder=d,Created=Directory.GetCreationTimeUtc(d)};Plans.Add(p);show(p.Name);
    if(files.Length!=1){p.Warn("Multiple VPX files. Inspect manually.");continue;}
    try{Inspect(p,files[0]);}catch(Exception e){p.Ops.Clear();p.Warn(e.Message);}
   }catch(Exception e){Messages.Add(e.Message);}
  }
 }
 void FileOp(Plan p,string src,string relative,string val=null){
  string dest=J(p.Folder,relative);
  if(File.Exists(dest)){if(!Safe(dest))p.Warn("Linked destination: "+relative);p.Kept++;return;}
  if(p.Ops.Any(o=>CI.Equals(o.To,dest)))return;
  if(Directory.Exists(dest)||!Safe(dest)||src!=null&&!Safe(src)){p.Warn("Path conflict or link: "+relative);return;}
  if(src!=null&&!File.Exists(src))return;
  p.Ops.Add(new Item{Kind=src==null?"Alias":"Copy",To=dest,From=src,Value=val,Size=src==null?val.Length:new FileInfo(src).Length});
 }
 void Pack(Plan p,string from,string to,string type,int depth=0){
  if(!Directory.Exists(from)||!Safe(from)||depth>10)return;
  foreach(string f in Directory.GetFiles(from)){
   string ext=Path.GetExtension(f).ToLowerInvariant();
   if(!Regex.IsMatch(ext,type))continue;
   FileOp(p,f,J(to,Path.GetFileName(f)));
  }
  foreach(string d in Directory.GetDirectories(from))Pack(p,d,J(to,Path.GetFileName(d)),type,depth+1);
 }
 public void Inspect(Plan p,string file){
  if(!Safe(file))throw new Exception("Linked table skipped");
  string side=Path.ChangeExtension(file,".vbs");
  if(File.Exists(side)){p.Warn("External VBS override. Review manually.");return;}
  string s=Reader.Script(file);
  string assignment=@"(?im)^[ \t]*(?:(?:private|public|const|dim|static|set)[ \t]+)*(?:cGameName|(?:Controller)?\.GameName)[ \t]*=[ \t]*";
  var vals=Regex.Matches(s,assignment+@"""([^""\r\n]+)""[ \t]*(?:'[^\r\n]*)?\r?$").Cast<Match>().Select(m=>m.Groups[1].Value).Distinct(CI).ToArray();
  if(vals.Length!=1||!Valid(vals[0])){p.Warn(vals.Length>1?"Multiple game IDs":"No unambiguous static game ID");return;}
  p.Id=vals[0];
  if(Regex.IsMatch(s,@"(?im)^[^'\r\n]*(?:Spike2UseVPMU\s*=\s*(?:True|1)|spike2\.vbs|VPMUnleashed)")){p.Warn("VPMU / Spike 2. Separate setup required.");return;}
  if(!Regex.IsMatch(s,@"(?im)^[ \t]*(?:call[ \t]+)?(?:loadvpm\b|(?:controller)?\.gamename[ \t]*=)")){p.Warn("No confirmed PinMAME use");return;}
  foreach(Match m in Regex.Matches(s,assignment+@"([^\r\n']*)")){
   string expr=m.Groups[1].Value.Trim();
   if(!CI.Equals(expr,"\""+p.Id+"\"")&&!CI.Equals(expr,"cGameName")){p.Warn("Dynamic game selection");return;}
  }
  string a=J(p.Folder,"pinmame","alias.txt");
  p.Rom=mapping.ContainsKey(p.Id)?mapping[p.Id]:p.Id;
  if(p.Rom==""||mapping.ContainsKey(p.Rom)&&!CI.Equals(p.Rom,p.Id)){p.Warn("Check shared alias");return;}
  bool alias=!CI.Equals(p.Id,p.Rom);
  if(File.Exists(a)){
   if(!Safe(a)){p.Warn("Alias file is a link");return;}
   var pairs=File.ReadAllLines(a).Where(l=>l.Trim()!="").Select(l=>l.Split(',').Select(x=>x.Trim()).ToArray()).ToArray();
   if(pairs.Length!=1||pairs[0].Length!=2||!CI.Equals(pairs[0][0],p.Id)||!Valid(pairs[0][1])||alias&&!CI.Equals(pairs[0][1],p.Rom)){
    p.Warn("Inspect local alias.txt. Existing file preserved.");return;
   }
   p.Rom=pairs[0][1];alias=!CI.Equals(p.Id,p.Rom);
  }
  string archive=J("roms",p.Rom+".zip"),local=J(p.Folder,"pinmame",archive);
  string source=J(Shared,archive);
  if(!File.Exists(local)&&!File.Exists(source)){p.Warn("Missing "+archive);return;}
  if(alias&&!File.Exists(a)&&File.Exists(J(Shared,"roms",p.Id+".zip"))){p.Warn("Both an alias and a direct ROM exist");return;} string selected=File.Exists(local)?local:source;
  if(!Safe(selected)||new FileInfo(selected).Length==0){p.Warn("Empty or linked ROM");return;}
  foreach(string folder in new[]{"pinmame","pinmame\\roms","pinmame\\nvram","pinmame\\cfg","altsound","medias","music","serum","vni"}){
   string path=J(p.Folder,folder);
   if(!Safe(path)||File.Exists(path))throw new Exception("Unsafe folder "+folder);
   if(!Directory.Exists(path))p.Ops.Add(new Item{Kind="Folder",To=path});
  }
  FileOp(p,source,J("pinmame",archive));
  if(alias)FileOp(p,null,@"pinmame\alias.txt",p.Id+","+p.Rom);
  foreach(string kind in new[]{"nvram","cfg"}){
   string name=p.Id+(kind=="cfg"?".cfg":".nv");
   FileOp(p,J(Shared,kind,name),J("pinmame",kind,name));
  }
  string id=p.Id;
  Pack(p,J(Shared,"altsound",id),J("altsound",id),@"^\.(csv|ini|txt|wav|mp3|ogg|flac|xml|json|aiff|aif)$");
  foreach(string kind in new[]{"serum","vni"}){
   string filter=kind=="serum"?@"^\.crom[a-z]*$":@"^\.(pal|vni)$";
   Pack(p,J(Shared,kind,id),J(kind,id),filter);
   Pack(p,J(Shared,"altcolor",id),J(kind,id),filter);
  }
  string color=J(Shared,"altcolor",id);
  if(Directory.Exists(color)&&Safe(color)&&Directory.GetFiles(color,"*.pac").Length>0)p.Warn("PAC color needs manual review");
  foreach(Match m in Regex.Matches(s,@"(?im)^[ \t]*(?:Call[ \t]+)?PlayMusic\b([^\r\n']*)")){
   var song=Regex.Match(m.Groups[1].Value,@"^\s*\(?\s*""([^""]+)""\s*(?:\)|,|$)");
   string track=song.Groups[1].Value.Replace('/','\\');
   if(!song.Success||track.Split('\\').Any(n=>n==""||n=="."||n==".."||n.EndsWith(" ")||n.EndsWith(".")||n.IndexOfAny(Path.GetInvalidFileNameChars())>=0)||!Regex.IsMatch(track,@"(?i)\.(mp3|ogg|wav|flac)$")){p.Warn("Review dynamic music");continue;}
   if(File.Exists(J(p.Folder,"music",track)))continue;
   if(String.IsNullOrEmpty(Music)||!File.Exists(J(Music,track)))p.Warn("Missing music: "+track);
   else FileOp(p,J(Music,track),J("music",track));
  }
 }


 static string Hash(string path){using(var fs=File.OpenRead(path))using(var alg=SHA256.Create())return BitConverter.ToString(alg.ComputeHash(fs));}
 public static string Apply(Plan p,Item op){
  string target=Path.GetFullPath(op.To);
  if(!target.StartsWith(Path.GetFullPath(p.Folder)+"\\",StringComparison.OrdinalIgnoreCase)||!Safe(target))throw new Exception("Destination changed or linked");
  if(op.Kind=="Folder"){Directory.CreateDirectory(target);return "Folder ready";}
  if(File.Exists(target))return "Already exists";
  if(op.From!=null&&(!Safe(op.From)||new FileInfo(op.From).Length!=op.Size))throw new Exception("Source changed");
  Directory.CreateDirectory(Path.GetDirectoryName(target));
  string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
  using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write)){
   if(op.From!=null){using(var input=File.OpenRead(op.From))input.CopyTo(output);}
   else{byte[] data=Encoding.ASCII.GetBytes(op.Value);output.Write(data,0,data.Length);}
  }
  if(op.From!=null?Hash(temp)!=Hash(op.From):File.ReadAllText(temp)!=op.Value)throw new Exception("Verification failed. Inspect "+temp);
  File.Move(temp,target);
  return "Verified";
 }
 public string Backup(string parent,Action<string> progress){
  parent=Path.GetFullPath(parent);
  if(!Directory.Exists(parent)||!Safe(parent))throw new IOException("Choose a physical backup folder.");
  foreach(string root in new[]{Shared,Tables,Music}){
   if(String.IsNullOrWhiteSpace(root))continue;
   string prefix=Path.GetFullPath(root).TrimEnd('\\')+"\\";
   if((parent.TrimEnd('\\')+"\\").StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new IOException("Choose a backup location outside the selected folders.");
  }
  string final=J(parent,"VPinMAME-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6));
  string part=final+".incomplete";
  var folders=new Stack<string>();folders.Push(Shared);
  var files=new List<string>();long bytes=0;
  while(folders.Count>0){
   string d=folders.Pop();
   if(!Safe(d))throw new IOException("Cannot back up a linked folder: "+d);
   progress("Inventory   "+d);
   foreach(string sub in Directory.GetDirectories(d))folders.Push(sub);
   foreach(string f in Directory.GetFiles(d)){
    if(!Safe(f))throw new IOException("Cannot back up a linked file: "+f);
    files.Add(f);bytes+=new FileInfo(f).Length;
   }
  }
  var drive=new DriveInfo(Path.GetPathRoot(parent));
  if(drive.AvailableFreeSpace<bytes)throw new IOException("Insufficient backup space.");
  progress(String.Format("{0:N0} files   {1:N1} GB",files.Count,bytes/1073741824d));
  if(Directory.Exists(part)||Directory.Exists(final))throw new IOException("Choose another backup destination.");
  Directory.CreateDirectory(part);
  try{
   int n=0;string source=Shared.TrimEnd('\\')+"\\";
   var dirs=new Stack<string>();dirs.Push(Shared);
   while(dirs.Count!=0){
    string d=dirs.Pop();
    foreach(string sub in Directory.GetDirectories(d)){
     if(!Safe(sub))throw new IOException("Source changed");
     Directory.CreateDirectory(J(part,sub.Substring(source.Length)));dirs.Push(sub);
    }
   }
   foreach(string f in files){
    progress(String.Format("Backup   {0} / {1}   {2}",++n,files.Count,Path.GetFileName(f)));
    string dest=J(part,f.Substring(source.Length));
    if(!Safe(f)||!Safe(dest))throw new IOException("Linked path detected");
    File.Copy(f,dest,false);
    if(Hash(f)!=Hash(dest))throw new IOException("Verification failed for "+f);
   }
   Directory.Move(part,final);return final;
  }catch(Exception e){throw new IOException(e.Message+"\nIncomplete backup: "+part);}
 }

 public static string Details(Plan p){
  var b=new StringBuilder();b.AppendLine(p.Name+"   |   "+p.Status+"   |   Game "+p.Id+"   |   ROM "+p.Rom);
  foreach(string s in p.Notes)b.AppendLine("Review: "+s);
  foreach(Item i in p.Ops)b.AppendLine(i.Kind+"  "+(i.From??i.Value??"")+"  ->  "+i.To);
  b.AppendLine("Existing file matches skipped: "+p.Kept);return b.ToString();
 }
}


public class Helper : Form {
 TextBox tables,shared,music,details,search;
 Label status;
 DataGridView grid=new DataGridView();
 Engine engine;
 Button scan,copy,save,all,clear;
 string report="";
 bool busy;
 CheckBox backup;
 Control Add(Control c,int x,int y,int w,int h,string s){
  c.SetBounds(x,y,w,h);c.Text=s;Controls.Add(c);return c;
 }
 Button Btn(int x,int y,int w,string name,Action a){
  var b=(Button)Add(new Button(),x,y,w,34,name);b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;
  b.BackColor=Color.FromArgb(35,69,98);b.ForeColor=Color.White;
  b.Click+=delegate{if(!busy)try{a();}catch(Exception ex){MessageBox.Show(ex.Message,"VPX 10.8 to 10.9 Migration Assistant");}};return b;
 }
 TextBox PathBox(int y,string label,string value){
  Add(new Label(),20,y+5,152,26,label);
  var t=(TextBox)Add(new TextBox(),173,y,641,30,value);
  t.TextChanged+=delegate{if(!busy){grid.Rows.Clear();engine=null;report="";if(status!=null)status.Text="Paths changed. Scan again.";}};
  Btn(826,y-4,122,"Browse...",delegate{
   using(var f=new FolderBrowserDialog()){f.SelectedPath=t.Text;f.ShowNewFolderButton=false;f.Description=label;
    if(f.ShowDialog()==DialogResult.OK)t.Text=f.SelectedPath;}
  });return t;
 }
 public Helper(){
  Text="VPX 10.8 to 10.9 Migration Assistant   |   Spacegoogie   •   0.2 beta";Font=new Font("Segoe UI",10);
  ClientSize=new Size(970,720);AutoScaleMode=AutoScaleMode.None;AutoScroll=true;StartPosition=FormStartPosition.CenterScreen;
  BackColor=Color.FromArgb(15,30,48);ForeColor=Color.White;
  var title=Add(new Label(),18,12,925,42,"VPX 10.8 to 10.9 Migration Assistant");title.Font=new Font("Segoe UI",19,FontStyle.Bold);
  string root=@"C:\VPX";
  tables=PathBox(65,"Tables",Path.Combine(root,"Tables"));
  shared=PathBox(106,"Shared VPinMAME",Path.Combine(root,"VPinMAME"));
  music=PathBox(147,"Music (optional)",Path.Combine(root,"Music"));
  scan=Btn(20,188,148,"1   Scan folders",Scan);scan.BackColor=Color.Teal;
  Add(new Label(),183,195,55,26,"Filter");
  search=(TextBox)Add(new TextBox(),240,191,270,30,"");
  search.TextChanged+=delegate{if(!busy)Filter();};
  all=Btn(523,188,159,"Select ready",()=>Mark(true));
  clear=Btn(693,188,90,"Clear",()=>Mark(false));
  save=Btn(794,188,154,"Save report",Save);
  Add(grid,20,235,928,244,"");grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;grid.RowHeadersVisible=false;
  grid.ForeColor=Color.FromArgb(20,35,55);grid.BackgroundColor=Color.FromArgb(29,49,70);
  grid.MultiSelect=false;grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.RowTemplate.Height=28;
  grid.Columns.Add(new DataGridViewCheckBoxColumn{HeaderText="Use",Width=46});
  foreach(string s in new[]{"Table folder","Game","ROM","Status","Steps","MB"}){
   int i=grid.Columns.Add(s,s);grid.Columns[i].ReadOnly=true;grid.Columns[i].Width=new[]{0,330,120,120,90,58,93}[i];
  }
  grid.CurrentCellDirtyStateChanged+=delegate{if(grid.IsCurrentCellDirty)grid.CommitEdit(DataGridViewDataErrorContexts.Commit);};
  grid.SelectionChanged+=delegate{if(details!=null&&grid.CurrentRow!=null&&grid.CurrentRow.Tag is Plan)details.Text=Engine.Details((Plan)grid.CurrentRow.Tag);};
  details=(TextBox)Add(new TextBox{Multiline=true,ReadOnly=true,WordWrap=false,ScrollBars=ScrollBars.Both},20,490,928,125,"Find your table files. Preview the changes. Copy them into place.");
  details.Font=new Font("Consolas",9);
  status=(Label)Add(new Label(),20,627,702,48,"Start with one table. Review rows are excluded from copying.");
  copy=Btn(730,630,218,"2   Copy selected",Copy);copy.BackColor=Color.Teal;
  backup=(CheckBox)Add(new CheckBox(),20,675,930,34,"Also back up the entire shared VPinMAME folder before copying. Originals are always kept.");
  FormClosing+=delegate(object o,FormClosingEventArgs e){e.Cancel=busy;};
 }
 void Lock(bool b){
  busy=b;foreach(Control c in Controls)if(!(c is Label))c.Enabled=!b;
  UseWaitCursor=b;
 }
 void Mark(bool on){foreach(DataGridViewRow r in grid.Rows)r.Cells[0].Value=on&&r.Visible&&((Plan)r.Tag).Status=="Ready";}
 void Filter(){
  grid.CurrentCell=null;details.Clear();
  foreach(DataGridViewRow r in grid.Rows){
   Plan p=(Plan)r.Tag;r.Visible=(p.Name+" "+p.Id+" "+p.Rom+" "+p.Status).IndexOf(search.Text,StringComparison.OrdinalIgnoreCase)>=0;
   if(!r.Visible)r.Cells[0].Value=false;
  }
 }
 void Scan(){
  grid.Rows.Clear();details.Clear();search.Clear();report="";engine=null;
  Lock(true);
  try{
   Engine e=new Engine(tables.Text.Trim(),shared.Text.Trim(),music.Text.Trim());int n=0;
   e.Scan(delegate(string name){status.Text="Reading "+(++n)+"   "+name;Application.DoEvents();});
   engine=e;
   var log=new StringBuilder("VPX 10.8 to 10.9 Migration Assistant    Preview\r\n");
   foreach(string msg in e.Messages)log.AppendLine(msg);
   foreach(Plan p in e.Plans.OrderByDescending(x=>x.Created)){
    var r=grid.Rows[grid.Rows.Add(false,p.Name,p.Id,p.Rom,p.Status,p.Ops.Count,(p.Bytes/1048576d).ToString("N1"))];
    r.Tag=p;r.Cells[0].ReadOnly=p.Status!="Ready" && p.Status!="Folders";
    if(p.Status=="Review")r.DefaultCellStyle.BackColor=Color.LemonChiffon;
    log.AppendLine(Engine.Details(p));
   }
   report=log.ToString();
   status.Text=String.Format("{0} folders    •    {1} ready    •    {2} review    •    {3} current    •    {4} folders only    •    {5} notes",n,e.Plans.Count(x=>x.Status=="Ready"),e.Plans.Count(x=>x.Status=="Review"),e.Plans.Count(x=>x.Status=="Current"),e.Plans.Count(x=>x.Status=="Folders"),e.Messages.Count);
   details.Text=e.Messages.Count>0?String.Join("\r\n",e.Messages):n==0?"No table subfolders found. Select the parent of your table folders.":Engine.Details((Plan)grid.Rows[0].Tag);
  }finally{Lock(false);}
 }
 void Save(){
  if(report.Length==0){MessageBox.Show("Scan first.");return;}
  using(var f=new SaveFileDialog{Filter="Text report|*.txt",FileName="VPX-report-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".txt"}){
   if(f.ShowDialog()==DialogResult.OK)using(var w=new StreamWriter(new FileStream(f.FileName,FileMode.CreateNew,FileAccess.Write)))w.Write(report);
  }
 }
 void Copy(){
  if(engine==null){MessageBox.Show("Run a fresh scan first.");return;}
  grid.EndEdit();
  var list=grid.Rows.Cast<DataGridViewRow>().Where(r=>r.Visible&&Convert.ToBoolean(r.Cells[0].Value)).Select(r=>(Plan)r.Tag).Where(p=>p.Status=="Ready"||p.Status=="Folders").ToList();
  if(list.Count==0){MessageBox.Show("Choose a Ready or Folders row first.");return;}
  string target=null;
  if(backup.Checked){
   using(var f=new FolderBrowserDialog{Description="Choose a separate backup location. Close VPX before continuing."}){
    if(f.ShowDialog()!=DialogResult.OK)return;
    target=f.SelectedPath;
   }
  }
  if(MessageBox.Show(String.Format("Add missing folders and files for {0} table(s)?\n{1:N1} MB to copy. Existing files stay in place.\n\n{2}",list.Count,list.Sum(p=>p.Bytes)/1048576d,engine.Tables)+(target==null?"":"\n\nFirst copy and verify the entire shared folder to "+target+"\\ (may require substantial space)."),"Confirm copy",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
  Lock(true);
  try{
   if(target!=null){
    string saved=engine.Backup(target,delegate(string msg){status.Text=msg;Application.DoEvents();});
    report+="\r\nVerified shared folder backup: "+saved+"\r\n";
    status.Text="Backup verified at "+saved;
   }
   int failed=0,done=0;var log=new StringBuilder("\r\nCOPY RESULTS\r\n");
   foreach(Plan p in list){
    try{
     status.Text="Copying "+p.Name;Application.DoEvents();
     foreach(Item i in p.Ops){string state=Engine.Apply(p,i);log.AppendLine(state+"   "+i.To);if(state=="Verified")done++;}
    }catch(Exception ex){failed++;log.AppendLine("STOPPED   "+p.Name+"   "+ex.Message);}
   }
   engine=null;report+=log.ToString();grid.Rows.Clear();details.Text=log.ToString();
   status.Text=done+" files verified. "+failed+" tables stopped. Save the report before rescanning.";
  }catch(Exception ex){status.Text="Stopped. Save the report for details.";report+="\r\nStopped: "+ex.Message;throw;}finally{Lock(false);}
 }
 [STAThread] public static void Main(){Application.EnableVisualStyles();Application.Run(new Helper());}
}

