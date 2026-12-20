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
 public bool Hard;
 public int Kept; public DateTime Created;
 public long Bytes {get{return Ops.Sum(o=>o.Size);}}
 public List<string> Present=new List<string>();
 public bool Selectable {get{return Status=="Ready"||Status=="Color"||Status=="Alias";}}
 public string Status {get{
  if(Hard)return "Review";
  if(Notes.Count>0&&Ops.Count==0)return Notes.All(n=>n=="No confirmed PinMAME use"||n=="No unambiguous static game ID")?"Unknown":"Review";
  if(Ops.Count==0)return "Current";
  if(Ops.All(i=>i.Kind=="Alias"))return "Alias";
  if(Ops.All(i=>new[]{"vni","serum"}.Any(d=>i.To.StartsWith(Path.Combine(Folder,d)+"\\",StringComparison.OrdinalIgnoreCase))))return "Color";
  return "Ready";
 }}
 public void Warn(string s){if(!Notes.Contains(s))Notes.Add(s);}
 public void WarnHard(string s){Hard=true;Warn(s);}
}
public class Engine {
 public string Tables,Shared,Music,VpxRoot,PinUp;
 public bool FlagMissingRom=true;
 public bool AddScreenRes;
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
 public Engine(string tables,string shared,string music,bool flagMissingRom=true,bool addScreenRes=false){
  Tables=Path.GetFullPath(tables);Shared=Path.GetFullPath(shared);Music=music;FlagMissingRom=flagMissingRom;AddScreenRes=addScreenRes;
  VpxRoot=Directory.GetParent(Tables)==null?Tables:Directory.GetParent(Tables).FullName;
  if(String.IsNullOrWhiteSpace(Music)&&Directory.Exists(J(VpxRoot,"Music")))Music=J(VpxRoot,"Music");
  foreach(string c in new[]{J(VpxRoot,"..","PinUPSystem"),J(VpxRoot,"PinUPSystem"),@"C:\PinUPSystem"}){string full=Path.GetFullPath(c);if(Directory.Exists(full)){PinUp=full;break;}}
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
    if(files.Length==0){Messages.Add("No VPX file in folder, skipped: "+Path.GetFileName(d));continue;}
    Plan p=new Plan{Name=Path.GetFileName(d),Folder=d,Created=Directory.GetCreationTimeUtc(d)};Plans.Add(p);show(p.Name);
    if(files.Length!=1){p.Warn("Multiple VPX files. Inspect manually.");continue;}
    try{Inspect(p,files[0]);}catch(Exception e){p.Ops.Clear();p.Warn(e.Message);}
   }catch(Exception e){Messages.Add(e.Message);}
  }
 }
 void FileOp(Plan p,string src,string relative,string val=null){
  string dest=J(p.Folder,relative);
  if(dest.Length>=260){p.Warn("Path too long for Windows (260 limit), skipped: "+relative+" - shorten the table folder name");return;}
  if(File.Exists(dest)){if(!Safe(dest))p.Warn("Linked destination: "+relative);p.Present.Add(dest);p.Kept++;return;}
  if(p.Ops.Any(o=>CI.Equals(o.To,dest)))return;
  if(Directory.Exists(dest)||!Safe(dest)||src!=null&&!Safe(src)){p.Warn("Path conflict or link: "+relative);return;}
  if(src!=null&&!File.Exists(src))return;
  p.Ops.Add(new Item{Kind=src==null?"Alias":"Copy",To=dest,From=src,Value=val,Size=src==null?val.Length:new FileInfo(src).Length});
 }
 void Pack(Plan p,string from,string to,string type,int depth=0,bool deep=true){
  if(!Directory.Exists(from)||!Safe(from)||depth>10)return;
  foreach(string f in Directory.GetFiles(from)){
   string ext=Path.GetExtension(f).ToLowerInvariant();
   if(!Regex.IsMatch(ext,type))continue;
   if(depth>0&&File.Exists(J(p.Folder,Path.GetDirectoryName(to),Path.GetFileName(f))))continue;
   FileOp(p,f,J(to,Path.GetFileName(f)));
  }
  foreach(string d in Directory.GetDirectories(from)){
   if(CI.Equals(Path.GetFileName(d),"Backup"))continue;
   if(deep)Pack(p,d,J(to,Path.GetFileName(d)),type,depth+1,deep);
  }
 }
 void PackAll(Plan p,string from,string to,int depth=0){
  if(!Directory.Exists(from)||!Safe(from)||depth>10)return;
  foreach(string f in Directory.GetFiles(from))FileOp(p,f,J(to,Path.GetFileName(f)));
  foreach(string d in Directory.GetDirectories(from)){if(CI.Equals(Path.GetFileName(d),"Backup"))continue;PackAll(p,d,J(to,Path.GetFileName(d)),depth+1);}
 }
 void Generic(Plan p,string file,string s,string id){
  string stem=Path.GetFileNameWithoutExtension(file);
  foreach(string ext in new[]{".directb2s",".ini",".pov"})FileOp(p,J(Tables,stem+ext),stem+ext);
  foreach(string ext in new[]{".directb2s.bak",".directb2s.disabled"}){
   string src=J(Tables,stem+ext);
   if(File.Exists(src)&&Safe(src)){try{if(File.ReadAllText(src).TrimStart().StartsWith("<"))FileOp(p,src,stem+".directb2s");}catch{}}
  }
  FileOp(p,J(VpxRoot,"POV",stem+".pov"),stem+".pov");
  foreach(string kind in new[]{"UltraDMD","FlexDMD"}){
   PackAll(p,J(Tables,stem+"."+kind),stem+"."+kind);
   PackAll(p,J(VpxRoot,stem+"."+kind),stem+"."+kind);
  }
  foreach(Match m in Regex.Matches(s,@"(?i)GetTextFile\s*\(\s*""([^""]+\.vbs)""")){
   string name=Path.GetFileName(m.Groups[1].Value);
   if(File.Exists(J(p.Folder,name))){p.Present.Add(J(p.Folder,name));continue;}
   FileOp(p,J(VpxRoot,"Scripts",name),J("scripts",name));
  }
  if(PinUp!=null){
   foreach(string name in new[]{id,stem}.Where(x=>!String.IsNullOrEmpty(x)).Distinct(CI))
    PackAll(p,J(PinUp,"PUPVideos",name),J("pupvideos",name));
   foreach(string mediaRoot in new[]{J(PinUp,"POPMedia","Visual Pinball"),J(PinUp,"POPMedia")}){
    if(!Directory.Exists(mediaRoot))continue;
    foreach(string cat in Directory.GetDirectories(mediaRoot))
     foreach(string f in Directory.GetFiles(cat))
      if(CI.Equals(Path.GetFileNameWithoutExtension(f),stem)||(!String.IsNullOrEmpty(id)&&CI.Equals(Path.GetFileNameWithoutExtension(f),id)))
       FileOp(p,f,J("medias",Path.GetFileName(cat),Path.GetFileName(f)));
   }
  }
  if(Regex.IsMatch(s,@"(?i)\b(SaveValue|LoadValue)\b"))FileOp(p,J(VpxRoot,"User","VPReg.stg"),J("user","VPReg.stg"));
  if(AddScreenRes){
   string src=File.Exists(J(Tables,"screenres.txt"))?J(Tables,"screenres.txt"):J(VpxRoot,"screenres.txt");
   FileOp(p,src,"screenres.txt");
  }
  foreach(Match m in Regex.Matches(s,@"(?im)^[ \t]*(?:Call[ \t]+)?PlayMusic\b([^\r\n']*)")){
   var song=Regex.Match(m.Groups[1].Value,@"^\s*\(?\s*""([^""]+)""\s*(?:\)|,|$)");
   string track=song.Groups[1].Value.Replace('/','\\');
   if(!song.Success||track.Split('\\').Any(n=>n==""||n=="."||n==".."||n.EndsWith(" ")||n.EndsWith(".")||n.IndexOfAny(Path.GetInvalidFileNameChars())>=0)||!Regex.IsMatch(track,@"(?i)\.(mp3|ogg|wav|flac)$")){p.Warn("Review dynamic music");continue;}
   if(File.Exists(J(p.Folder,"music",track))){p.Present.Add(J(p.Folder,"music",track));continue;}
   if(String.IsNullOrEmpty(Music)||!File.Exists(J(Music,track)))p.Warn("Missing music: "+track);
   else FileOp(p,J(Music,track),J("music",track));
  }
 }
 void LocalRomsPresent(Plan p){
  string roms=J(p.Folder,"pinmame","roms");
  if(Directory.Exists(roms))foreach(string f in Directory.GetFiles(roms,"*.zip"))p.Present.Add(f);
 }
 class GameIdScan{
  public List<string> Values=new List<string>();
  public bool Dynamic,PinMame;
 }
 static string StripComment(string line){
  bool inString=false;
  for(int i=0;i<line.Length;i++){
   char c=line[i];
   if(c=='"'){
    if(inString&&i+1<line.Length&&line[i+1]=='"'){i++;continue;}
    inString=!inString;
   }else if(c=='\''&&!inString)return line.Substring(0,i);
  }
  return line;
 }
 // A .GameName only names a ROM when it belongs to the PinMAME Controller.
 // FlexDMD, UltraDMD and other display objects also have a .GameName, and
 // theirs is just a display identifier. It must never trigger a ROM check.
 static GameIdScan ScanGameIds(string script){
  var scan=new GameIdScan();
  var withStack=new List<string>();
  var objects=new Dictionary<string,string>(CI);
  foreach(string raw in Regex.Split(script,"\r\n|\n|\r")){
   string line=StripComment(raw).Trim();
   if(line=="")continue;
   if(Regex.IsMatch(line,@"(?i)^end[ \t]+with\b")){
    if(withStack.Count>0)withStack.RemoveAt(withStack.Count-1);
    continue;
   }
   var withMatch=Regex.Match(line,@"(?i)^with[ \t]+(.+)$");
   if(withMatch.Success){withStack.Add(withMatch.Groups[1].Value.Trim());continue;}
   // Remember what each object variable actually is. Creating a
   // VPinMAME.Controller proves nothing by itself: some FlexDMD tables
   // create one and never give it a game name.
   var created=Regex.Match(line,@"(?i)^(?:set[ \t]+)?([A-Za-z_][A-Za-z0-9_]*)[ \t]*=[ \t]*CreateObject[ \t]*\([ \t]*""([^""]+)""");
   if(created.Success)objects[created.Groups[1].Value]=created.Groups[2].Value;
   // A call, not the Sub LoadVPM declaration some FlexDMD tables carry.
   if(Regex.IsMatch(line,@"(?i)^(?:call[ \t]+)?loadvpm\b"))scan.PinMame=true;
   var m=Regex.Match(line,@"(?i)^(?:(?:private|public|const|dim|static|set)[ \t]+)*(cGameName|[A-Za-z_][A-Za-z0-9_]*\.GameName|\.GameName)[ \t]*=[ \t]*(.+)$");
   if(!m.Success)continue;
   string target=m.Groups[1].Value;
   string expr=m.Groups[2].Value.Trim();
   bool isController=false;
   if(!CI.Equals(target,"cGameName")){
    string owner=CI.Equals(target,".GameName")
     ?(withStack.Count>0?withStack[withStack.Count-1]:"")
     :target.Substring(0,target.Length-".GameName".Length);
    string progId;
    // If we know what the variable is, believe that over its name: a
    // Controller variable can hold a B2S.Server or VPROC.Controller.
    isController=objects.TryGetValue(owner,out progId)
     ?CI.Equals(progId,"VPinMAME.Controller")
     :CI.Equals(owner,"Controller");
    if(!isController)continue; // FlexDMD / UltraDMD / other display ID, not a ROM
   }
   if(isController)scan.PinMame=true;
   var literal=Regex.Match(expr,@"^""([^""\r\n]+)""$");
   if(literal.Success){
    if(!scan.Values.Contains(literal.Groups[1].Value,CI))scan.Values.Add(literal.Groups[1].Value);
   }else if(!CI.Equals(expr,"cGameName")){
    scan.Dynamic=true;
   }
  }
  return scan;
 }
 public void Inspect(Plan p,string file){
  if(!Safe(file))throw new Exception("Linked table skipped");
  string side=Path.ChangeExtension(file,".vbs");
  string s=File.Exists(side)&&Safe(side)?File.ReadAllText(side):Reader.Script(file);
  var ids=ScanGameIds(s);
  Generic(p,file,s,ids.Values.Count==1?ids.Values[0]:"");
  if(ids.Dynamic){p.WarnHard("Dynamic game selection");return;}
  if(ids.Values.Count>1){p.WarnHard("Multiple game IDs");return;}
  if(ids.Values.Count==0){
   LocalRomsPresent(p);
   if(ids.PinMame&&p.Present.Count==0)p.Warn("No unambiguous static game ID");
   return;
  }
  p.Id=ids.Values[0];
  if(!Valid(p.Id)){p.Warn("No unambiguous static game ID");return;}
  if(Regex.IsMatch(s,@"(?im)^[^'\r\n]*(?:Spike2UseVPMU\s*=\s*(?:True|1)|spike2\.vbs|VPMUnleashed)")){p.WarnHard("VPMU / Spike 2. Separate setup required.");return;}
  if(!ids.PinMame){
   // Only a cGameName and/or a display identifier. No PinMAME use was
   // confirmed, so there is no ROM to look for and nothing to flag.
   LocalRomsPresent(p);
   return;
  }
  string a=J(p.Folder,"pinmame","alias.txt");
  p.Rom=mapping.ContainsKey(p.Id)?mapping[p.Id]:p.Id;
  if(p.Rom==""||mapping.ContainsKey(p.Rom)&&!CI.Equals(p.Rom,p.Id)){p.WarnHard("Check shared alias");return;}
  bool alias=!CI.Equals(p.Id,p.Rom);
  if(File.Exists(a)){
   if(!Safe(a)){p.Warn("Alias file is a link");return;}
   var pairs=File.ReadAllLines(a).Where(l=>l.Trim()!="").Select(l=>l.Split(',').Select(x=>x.Trim()).ToArray()).ToArray();
   if(pairs.Length!=1||pairs[0].Length!=2||!CI.Equals(pairs[0][0],p.Id)||!Valid(pairs[0][1])||alias&&!CI.Equals(pairs[0][1],p.Rom)){
    p.WarnHard("Inspect local alias.txt. Existing file preserved.");return;
   }
   p.Rom=pairs[0][1];alias=!CI.Equals(p.Id,p.Rom);
  }
  string archive=J("roms",p.Rom+".zip"),local=J(p.Folder,"pinmame",archive);
  string source=J(Shared,archive);
  if(!File.Exists(local)&&!File.Exists(source)){if(FlagMissingRom)p.Warn("Missing "+archive);return;}
  if(alias&&!File.Exists(a)&&File.Exists(J(Shared,"roms",p.Id+".zip"))){p.WarnHard("Both an alias and a direct ROM exist");return;} string selected=File.Exists(local)?local:source;
  if(!Safe(selected)||new FileInfo(selected).Length==0){p.Warn("Empty or linked ROM");return;}
  foreach(string folder in new[]{"pinmame","pinmame\\roms","pinmame\\nvram","pinmame\\cfg","altsound","medias","music","serum","vni"}){
   string path=J(p.Folder,folder);
   if(!Safe(path)||File.Exists(path))throw new Exception("Unsafe folder "+folder);
   // Create parent folders only when writing a selected file.
  }
  FileOp(p,source,J("pinmame",archive));
  if(alias)FileOp(p,null,@"pinmame\alias.txt",p.Id+","+p.Rom);
  foreach(string nm in new[]{p.Id,p.Rom}.Distinct(CI)){
   foreach(string kind in new[]{"nvram","cfg"}){
    string name=nm+(kind=="cfg"?".cfg":".nv");
    FileOp(p,J(Shared,kind,name),J("pinmame",kind,name));
   }
   string samples=J(Shared,"samples");
   if(Directory.Exists(samples))foreach(string f in Directory.GetFiles(samples,nm+".*"))FileOp(p,f,J("pinmame","samples",Path.GetFileName(f)));
  }
  string id=p.Id;
  if(Directory.Exists(J(p.Folder,"altsound",id))&&Directory.GetFiles(J(p.Folder,"altsound",id)).Length>0){foreach(string f in Directory.GetFiles(J(p.Folder,"altsound",id)))p.Present.Add(f);}
  else foreach(string nm in new[]{id,p.Rom}.Distinct(CI))Pack(p,J(Shared,"altsound",nm),J("pinmame","altsound",id),@"^\.(csv|ini|txt|wav|mp3|ogg|flac|xml|json|aiff|aif)$");
  foreach(string kind in new[]{"serum","vni"}){
   string filter=kind=="serum"?@"^\.(crom[a-z]*|crz)$":@"^\.(pal|vni)$";
   string legacy=J(p.Folder,"pinmame","altcolor",id);
   if(Directory.Exists(legacy)&&Directory.GetFiles(legacy).Any(f=>Regex.IsMatch(Path.GetExtension(f).ToLowerInvariant(),filter))){
    foreach(string f in Directory.GetFiles(legacy))p.Present.Add(f);
   }else{
    foreach(string nm in new[]{id,p.Rom}.Distinct(CI)){
     Pack(p,J(p.Folder,"altcolor",nm),J(kind,id),filter,0,false);
     Pack(p,J(Shared,kind,nm),J(kind,id),filter,0,false);
     Pack(p,J(Shared,"altcolor",nm),J(kind,id),filter,0,false);
    }
   }
  }
  string color=J(Shared,"altcolor",id);
  if(Directory.Exists(color)&&Safe(color)&&Directory.GetFiles(color,"*.pac").Length>0)p.Warn("PAC color needs manual review");
  foreach(string nm in new[]{id,p.Rom}.Distinct(CI))Pack(p,J(Shared,"altcolor",nm),J("pinmame","altcolor",id),@"^\.(?!pal$|vni$|crom|crz$|pac$).+$",0,false);

 }


 static string Hash(string path){using(var fs=File.OpenRead(path))using(var alg=SHA256.Create())return BitConverter.ToString(alg.ComputeHash(fs));}
 public static string Apply(Plan p,Item op){
  string target=Path.GetFullPath(op.To);
  if(!target.StartsWith(Path.GetFullPath(p.Folder)+"\\",StringComparison.OrdinalIgnoreCase)||!Safe(target))throw new Exception("Destination changed or linked");
  if(op.Kind=="Folder"){Directory.CreateDirectory(target);return "Folder ready";}
  if(File.Exists(target))return "Already exists";
  if(op.From!=null&&(!Safe(op.From)||new FileInfo(op.From).Length!=op.Size))throw new Exception("Source changed");
  Directory.CreateDirectory(Path.GetDirectoryName(target));
  string temp=Path.Combine(Path.GetDirectoryName(target),"~"+Guid.NewGuid().ToString("N").Substring(0,6)+".tmp");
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
  if(p.Status=="Current")b.AppendLine("No file additions identified. Gameplay has not been tested.");
  if(p.Status=="Color")b.AppendLine("Color only. Optional display files. The table may already play fine. Verify your existing color setup before selecting.");
  if(p.Status=="Alias")b.AppendLine("Alias only. The only missing piece is the local alias.txt. Tables that already have a local alias count as Current.");
  if(p.Status=="Unknown")b.AppendLine("The script does not clearly identify a game, so no files were guessed. If the folder already has its pinmame files and the table plays, leave it alone.");
  if(!p.Selectable && p.Notes.Count>0)b.AppendLine("Copy disabled. Identification or setup needs a manual look.");
  foreach(Item i in p.Ops)b.AppendLine(i.Kind+" from  "+(i.From??i.Value??"")).AppendLine("       to  "+i.To);
  foreach(string file in p.Present.Distinct())b.AppendLine("Already present  "+file);
  return b.ToString();
 }
}


public class Helper : Form {
 TextBox tables,shared,music,search;
 Label status;

 Engine engine;
 Button scan,copy;
 string report="";
 string summary="";
 bool busy;
 CheckBox backup;
 CheckBox screenRes;
 Control Add(Control c,int x,int y,int w,int h,string s){
  c.SetBounds(x,y,w,h);c.Text=s;Controls.Add(c);return c;
 }
 Button Btn(int x,int y,int w,string name,Action a){
  var b=(Button)Add(new Button(),x,y,w,34,name);b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;
  b.BackColor=Color.FromArgb(58,110,160);b.ForeColor=Color.White;
  b.Click+=delegate{if(!busy)try{a();}catch(Exception ex){MessageBox.Show(ex.Message,"VPX 10.8 to 10.9 Migration Assistant");}};return b;
 }
 TextBox PathBox(int y,string label,string value){
  Add(new Label(),20,y+5,152,26,label);
  var t=(TextBox)Add(new TextBox(),173,y,641,30,value);
  t.TextChanged+=delegate{if(!busy){checkedPlans.Clear();ResetView();engine=null;report="";summary="";if(status!=null)status.Text="Paths changed. Scan again.";}};
  Btn(826,y-4,122,"Browse...",delegate{
   using(var f=new FolderBrowserDialog()){f.SelectedPath=t.Text;f.ShowNewFolderButton=false;f.Description=label;
    if(f.ShowDialog()==DialogResult.OK)t.Text=f.SelectedPath;}
  });return t;
 }
 TreeView pick,source,dest;
 CheckBox extras;
 CheckBox flagMissing;
 Plan selected;
 HashSet<Plan> checkedPlans=new HashSet<Plan>();
 bool restoringChecks;
 List<Item> shown=new List<Item>();
 ImageList icons=new ImageList();
 TreeView Tree(int x,int w){
  var t=(TreeView)Add(new TreeView(),x,239,w,318,"");
  t.ImageList=icons;t.ItemHeight=26;t.HideSelection=false;t.ShowNodeToolTips=true;t.BorderStyle=BorderStyle.None;
  return t;
 }
 public Helper(){
  Text="VPXVRC Tool   /   VPX Migration Assistant   0.28 beta";
  try{string ip=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"icon.ico");if(File.Exists(ip))Icon=new Icon(ip);}catch{}
  Font=new Font("Segoe UI",10);ClientSize=new Size(1130,725);AutoScroll=true;
  BackColor=Color.FromArgb(16,35,53);ForeColor=Color.White;
  Add(new Label(),20,10,800,34,"VPX    /    Preview your table folders").Font=new Font("Segoe UI",16,FontStyle.Bold);
  tables=PathBox(52,"Tables",@"C:\VPX\Tables");
  shared=PathBox(88,"Shared PinMAME",@"C:\VPX\VPinMAME");
  music=PathBox(124,"Music (optional)","");
  scan=Btn(964,52,146,"Scan folders",Scan);scan.Height=66;scan.BackColor=Color.FromArgb(0,150,150);
  Btn(964,122,146,"Save report",Save);
  search=(TextBox)Add(new TextBox(),20,171,287,28,"");
  search.TextChanged+=delegate{if(!busy)Filter();};
  Add(new Label(),315,174,230,26,"Search by table or ROM");
  extras=(CheckBox)Add(new CheckBox(),560,169,180,30,"Color + aliases");StyleToggle(extras,Color.SeaGreen);
  flagMissing=(CheckBox)Add(new CheckBox(),747,169,175,30,"Flag missing ROMs");flagMissing.Checked=false;StyleToggle(flagMissing,Color.DarkOrange);
  flagMissing.CheckedChanged+=delegate{if(engine!=null)status.Text="Missing-ROM flag changed. Scan again to apply it.";};
  extras.CheckedChanged+=delegate{Preview();UpdateCopyButton();};extras.Checked=true;
  Btn(930,166,180,"Technical details",delegate{
   using(var f=new Form{Text="Scan details",Width=850,Height=550}){
    f.Controls.Add(new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,Text=(selected==null?"":Engine.Details(selected))+"\r\nScan notes\r\n"+(engine==null?"":String.Join(Environment.NewLine,engine.Messages))});
    f.ShowDialog(this);
   }
  });
  icons.ColorDepth=ColorDepth.Depth32Bit;icons.ImageSize=new Size(20,20);
  foreach(Color c in new[]{Color.Goldenrod,Color.SlateGray,Color.Teal,Color.SeaGreen}){
   var b=new Bitmap(20,20);using(var g=Graphics.FromImage(b))using(var brush=new SolidBrush(c)){
    if(icons.Images.Count%2==0){g.FillRectangle(brush,1,3,8,5);g.FillRectangle(brush,1,6,18,12);}
    else{g.FillRectangle(brush,4,1,12,18);g.DrawLine(Pens.White,6,7,13,7);g.DrawLine(Pens.White,6,11,13,11);}
   }icons.Images.Add(b);
  }
  Add(new Label(),20,211,95,25,"1  Pick tables");
  var selectAll=Btn(118,207,92,"Select all",delegate{
   int added=0;
   foreach(TreeNode n in AllNodes(pick.Nodes)){
    Plan plan=n.Tag as Plan;
    if(plan==null)continue;
    if(checkedPlans.Add(plan))added++;
    restoringChecks=true;n.Checked=true;restoringChecks=false;
   }
   UpdateCopyButton();
   status.Text=summary+"\r\nSelect all checked every visible table. "+checkedPlans.Count+" table(s) checked, "+checkedPlans.Sum(x=>VisibleOps(x).Count)+" file(s) can copy. Tables with nothing to add or paused for review are skipped in the confirmation. Uncheck any you do not want.";
  });selectAll.Height=28;
  var clearChecks=Btn(214,207,93,"Clear checks",delegate{checkedPlans.Clear();Filter();});clearChecks.Height=28;
  Add(new Label(),321,211,350,25,"2    Files available to copy");
  Add(new Label(),692,211,416,25,"3    Table after copy    /    Green = new");
  pick=Tree(20,287);source=Tree(321,322);dest=Tree(692,418);
  foreach(TreeView t in new[]{pick,source,dest})AddOpenLocation(t);
  pick.CheckBoxes=true;
  pick.AfterCheck+=delegate(object sender,TreeViewEventArgs e){
   if(restoringChecks||e.Node==null)return;
   if(e.Node.Tag is string){
    foreach(TreeNode child in AllNodes(e.Node.Nodes)){
     Plan cp=child.Tag as Plan;if(cp==null)continue;
     if(e.Node.Checked)checkedPlans.Add(cp);else checkedPlans.Remove(cp);
     restoringChecks=true;child.Checked=e.Node.Checked;restoringChecks=false;
    }
    UpdateCopyButton();
    status.Text=summary+"\r\n"+checkedPlans.Count+" table(s) checked, "+checkedPlans.Sum(x=>VisibleOps(x).Count)+" file(s) can copy. Tables with nothing safe to add are skipped in the confirmation.";
    return;
   }
   Plan plan=e.Node.Tag as Plan;if(plan==null)return;
   if(e.Node.Checked){
    checkedPlans.Add(plan);
    if(!extras.Checked&&plan.Selectable&&plan.Ops.Count>0&&VisibleOps(plan).Count==0)extras.Checked=true;
   }else checkedPlans.Remove(plan);
   UpdateCopyButton();
   status.Text=summary+"\r\n"+checkedPlans.Count+" table(s) checked, "+checkedPlans.Sum(x=>VisibleOps(x).Count)+" file(s) can copy."
    +(e.Node.Checked&&VisibleOps(plan).Count==0?" "+plan.Name+" is checked, but it has nothing safe to add right now, so it will be skipped in the review.":"")
    +" Clicking a name still previews that one table.";
  };
  Add(new Label(),649,361,42,48,"➜").Font=new Font("Segoe UI Symbol",21);
  pick.AfterSelect+=delegate{
   selected=pick.SelectedNode==null?null:pick.SelectedNode.Tag as Plan;
   Preview();
   if(selected==null&&pick.SelectedNode!=null)status.Text=summary+"\r\n"+pick.SelectedNode.ToolTipText;
  };
  dest.BeforeExpand+=delegate(object sender,TreeViewCancelEventArgs e){try{LoadChildren(e.Node);}catch(Exception ex){status.Text=ex.Message;e.Cancel=true;}};
  status=(Label)Add(new Label(),20,567,1090,48,"Choose your folders above, then scan. Scanning changes nothing.");
  screenRes=(CheckBox)Add(new CheckBox(),20,612,705,28,"Also add screenres.txt to each table folder (stops the VPX 10.9 warning)");screenRes.Checked=false;StyleToggle(screenRes,Color.SeaGreen);
  screenRes.CheckedChanged+=delegate{if(engine!=null)status.Text="screenres.txt option changed. Scan again to apply it.";};
  backup=(CheckBox)Add(new CheckBox(),20,644,705,32,"Back up shared PinMAME before copying. Originals stay in place.");backup.Checked=true;StyleToggle(backup,Color.Firebrick);
  copy=Btn(760,640,350,"Review copy",Copy);copy.Enabled=false;copy.BackColor=Color.FromArgb(0,150,150);
  Add(new Label(),20,685,1070,30,"Only checked tables can change, after review. Right-click or double-click any item to open its location. No files are moved or replaced.");
  FormClosing+=delegate(object o,FormClosingEventArgs e){e.Cancel=busy;};
 }
 void AddOpenLocation(TreeView t){
  var menu=new ContextMenuStrip();
  var item=new ToolStripMenuItem("Open location");
  item.Click+=delegate{OpenLocation(t.SelectedNode);};
  menu.Items.Add(item);t.ContextMenuStrip=menu;
  t.NodeMouseClick+=delegate(object o,TreeNodeMouseClickEventArgs e){if(e.Button==MouseButtons.Right)t.SelectedNode=e.Node;};
  t.NodeMouseDoubleClick+=delegate(object o,TreeNodeMouseClickEventArgs e){OpenLocation(e.Node);};
 }
 void OpenLocation(TreeNode n){
  if(n==null)return;
  string path=null;
  Plan plan=n.Tag as Plan;
  if(plan!=null)path=plan.Folder;
  else foreach(string c in new[]{n.Tag as string,n.Name,n.ToolTipText})if(!String.IsNullOrEmpty(c)&&(File.Exists(c)||Directory.Exists(c))){path=c;break;}
  if(path==null&&selected!=null)path=selected.Folder;
  if(path==null||!File.Exists(path)&&!Directory.Exists(path)){status.Text="No location to open for that item yet.";return;}
  try{
   if(Directory.Exists(path))System.Diagnostics.Process.Start("explorer.exe","\""+path+"\"");
   else System.Diagnostics.Process.Start("explorer.exe","/select,\""+path+"\"");
  }catch(Exception ex){status.Text=ex.Message;}
 }
 void StyleToggle(CheckBox c,Color onColor){
  string label=c.Text;
  c.Appearance=Appearance.Button;c.FlatStyle=FlatStyle.Flat;
  c.FlatAppearance.BorderColor=Color.White;c.FlatAppearance.BorderSize=2;
  c.TextAlign=ContentAlignment.MiddleLeft;
  Action paint=delegate{
   c.BackColor=c.Checked?onColor:Color.White;
   c.ForeColor=c.Checked?Color.White:Color.Black;
   c.Text=(c.Checked?"✓  ":"○  ")+label;
  };
  c.CheckedChanged+=delegate{paint();};
  paint();
 }
 void ResetView(){
  selected=null;pick.Nodes.Clear();source.Nodes.Clear();dest.Nodes.Clear();shown.Clear();UpdateCopyButton();
 }
 void Lock(bool value){
  busy=value;foreach(Control c in Controls)if(!(c is Label))c.Enabled=!value;
  UseWaitCursor=value;UpdateCopyButton();
 }
 List<Item> VisibleOps(Plan p){
  if(p==null||!p.Selectable)return new List<Item>();
  return p.Ops.Where(i=>extras==null||extras.Checked||!Optional(i,p)).ToList();
 }
 void UpdateCopyButton(){
  if(copy==null)return;
  int tables=checkedPlans.Count;
  int files=tables>0?checkedPlans.Sum(x=>VisibleOps(x).Count):shown.Count;
  copy.Text=tables>0?"Review copy ("+tables+" tables, "+files+" files)":"Review copy";
  copy.Enabled=!busy&&files>0;
 }
 IEnumerable<TreeNode> AllNodes(TreeNodeCollection nodes){
  foreach(TreeNode n in nodes){
   yield return n;
   foreach(TreeNode child in AllNodes(n.Nodes))yield return child;
  }
 }
 void Filter(){
  ResetView();if(engine==null)return;
  string q=search.Text.Trim();
  var groups=new[]{
   new{Title="NEEDS DOING",Tip="These tables have files that can be added. Check the ones you want, then review.",Match=new Func<Plan,bool>(x=>x.Status=="Ready"||x.Status=="Color"||x.Status=="Alias"),Color=Color.FromArgb(0,150,150)},
   new{Title="WHAT'S ALREADY THERE",Tip="Tables with nothing to add. Click one to see why.",Match=new Func<Plan,bool>(x=>x.Status!="Ready"&&x.Status!="Color"&&x.Status!="Alias"),Color=Color.Gray}
  };
  pick.BeginUpdate();
  try{
   foreach(var g in groups){
    var plans=engine.Plans.Where(x=>g.Match(x))
     .Where(x=>(x.Name+" "+x.Id+" "+x.Rom+" "+x.Status+" "+String.Join(" ",x.Notes)).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)
     .OrderBy(x=>x.Status=="Ready"?0:x.Status=="Color"?1:x.Status=="Alias"?2:3).ThenBy(x=>x.Name).ToList();
    if(plans.Count==0)continue;
    var group=pick.Nodes.Add(g.Title,g.Title+"  ("+plans.Count+")",0,0);
    group.Tag="group";group.ToolTipText=g.Tip;
    group.NodeFont=new Font("Segoe UI",10,FontStyle.Bold);group.ForeColor=g.Color;
    foreach(Plan plan in plans){
     var n=group.Nodes.Add(plan.Folder,plan.Name,0,0);
     n.Tag=plan;n.ToolTipText=plan.Folder;
     restoringChecks=true;n.Checked=checkedPlans.Contains(plan);restoringChecks=false;
    }
    restoringChecks=true;group.Checked=plans.All(x=>checkedPlans.Contains(x));restoringChecks=false;
    if(g.Title=="NEEDS DOING"||q!="")group.Expand();
   }
  }finally{pick.EndUpdate();}
  TreeNode first=AllNodes(pick.Nodes).FirstOrDefault(n=>n.Tag is Plan);
  if(first!=null)pick.SelectedNode=first;
  else status.Text=summary+"\r\nNo tables match that search.";
 }
 void LoadChildren(TreeNode root){
  if(root.Tag==null)return;
  string path=(string)root.Tag;root.Tag=null;root.Nodes.Clear();
  try{
   if(!Engine.Safe(path))throw new IOException();
   foreach(string f in Directory.GetFileSystemEntries(path).OrderByDescending(x=>Directory.Exists(x)).ThenBy(x=>x)){
    bool dir=Directory.Exists(f);int k=dir?0:1;
    var n=root.Nodes.Add(f,Path.GetFileName(f),k,k);n.ToolTipText=f;
    if(dir){n.Tag=f;n.Nodes.Add("Expand");}
   }
  }catch{root.Nodes.Add("Cannot display this folder");throw new IOException("Cannot inspect "+path);}
 }
 bool Optional(Item i,Plan p){
  return i.Kind=="Alias"||new[]{"vni","serum"}.Any(d=>i.To.StartsWith(Path.Combine(p.Folder,d)+"\\",StringComparison.OrdinalIgnoreCase));
 }
 static string Explain(string reason){
  if(reason=="No confirmed PinMAME use")return "This table may not use a ROM. The script did not confirm one.";
  if(reason=="No unambiguous static game ID")return "The script does not identify a single game. No ROM was guessed.";
  if(reason=="Review dynamic music")return "The script chooses music while playing. Its filenames could not be verified.";
  if(reason.StartsWith("Missing music:"))return reason+" was not found in the music folder the tool searched. Nothing was copied for this table.";
  if(reason.StartsWith("Missing "))return reason+" was not found in this table folder or the shared roms folder the tool searched. If the table plays, the ROM is somewhere the tool did not look, or an alias points to it. Nothing was copied for this table.";
  return reason;
 }
 void Preview(){
  if(source==null||dest==null)return;
  source.Nodes.Clear();dest.Nodes.Clear();shown.Clear();
  Plan p=selected;if(p==null){UpdateCopyButton();return;}
  try{
   var root=dest.Nodes.Add(p.Folder,p.Name,0,0);root.Tag=p.Folder;root.ToolTipText=p.Folder;LoadChildren(root);
   var dirs=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(Item i in VisibleOps(p)){
    string parent=i.From==null?"Create local alias":Path.GetDirectoryName(i.From);
    var group=source.Nodes[parent]??source.Nodes.Add(parent,parent,0,0);
    group.ToolTipText=parent;
    group.Nodes.Add(i.To,i.From==null?i.Value:Path.GetFileName(i.From),1,1).ToolTipText=i.From??i.Value;
    var node=root;string path=p.Folder;
    foreach(string part in i.To.Substring(p.Folder.Length+1).Split('\\')){
     LoadChildren(node);path=Path.Combine(path,part);
     bool file=String.Equals(path,i.To,StringComparison.OrdinalIgnoreCase);
     var child=node.Nodes[path];
     if(child==null){
      int k=file?3:2;child=new TreeNode(part+"   + new",k,k);child.Name=path;node.Nodes.Insert(0,child);
      child.ForeColor=Color.Teal;child.ToolTipText=path;if(!file)dirs.Add(path);
     }else if(file)throw new IOException("Destination changed. Scan again.");
     node.Expand();node=child;
    }
    shown.Add(i);
   }
   root.Expand();source.ExpandAll();dest.TopNode=root;
   if(shown.Count>0){
    status.Text=summary+"\r\n"+p.Name+"   •   Add "+shown.Count+" file(s) in "+dirs.Count+" new folder(s)."
     +(p.Status=="Color"?" Color only means display color files can be added. The table may already play fine without them.":"")
     +(p.Status=="Alias"?" Alias only means the only missing piece is the local alias.txt. Tables that already have one count as Done, which is why this number is small.":"")
     +(checkedPlans.Count>0?" "+checkedPlans.Count+" table(s) are checked for review.":" Check any tables you want, then review them together.");
   }else{
    source.Nodes.Add(p.Notes.Count>0?"Nothing proposed - here is why:":"No files to add");
    foreach(string n in p.Notes)source.Nodes.Add(Explain(n));
    if(p.Notes.Count==0&&p.Present.Count>0)source.Nodes.Add("Already in this table folder: "+p.Present.Count+" file(s)");
    status.Text=summary+"\r\n"+(p.Notes.Count>0?"Nothing to add here. "+String.Join("  ",p.Notes.Select(Explain)):p.Ops.Count>0&&!extras.Checked?"Optional color or alias files are hidden. Turn on Include color files and aliases above to review them. Nothing is selected for copying.":"No standard files to add. Existing files stay in place. Gameplay has not been tested.");
   }
  }catch(Exception ex){shown.Clear();status.Text=ex.Message;}
  UpdateCopyButton();
 }
 void Scan(){
  checkedPlans.Clear();ResetView();search.Clear();engine=null;report="";summary="";Lock(true);
  try{
   var e=new Engine(tables.Text.Trim(),shared.Text.Trim(),music.Text.Trim(),flagMissing.Checked,screenRes.Checked);
   e.Scan(delegate(string name){status.Text="Reading "+name;Application.DoEvents();});
   engine=e;
   int need=e.Plans.Count(p=>p.Status=="Ready"||p.Status=="Color"||p.Status=="Alias");
   summary=e.Plans.Count+(e.Plans.Count==1?" table":" tables")+" scanned. "+need+(need==1?" needs":" need")+" doing. "+(e.Plans.Count-need)+" already there, nothing to add. Scanning changed nothing.";
   report=summary+Environment.NewLine+String.Join(Environment.NewLine,e.Messages)+Environment.NewLine+String.Join(Environment.NewLine,e.Plans.Select(p=>Engine.Details(p)));
   Filter();
  }finally{Lock(false);}
 }
 void Save(){
  if(report.Length==0){MessageBox.Show("Scan first.");return;}
  using(var f=new SaveFileDialog{Filter="Text report|*.txt",FileName="VPX-report-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".txt"}){
   if(f.ShowDialog()==DialogResult.OK)using(var w=new StreamWriter(new FileStream(f.FileName,FileMode.Create,FileAccess.Write)))w.Write(report);
  }
 }
 void Copy(){
  if(engine==null){MessageBox.Show("Run a fresh scan first.");return;}
  var jobs=new List<KeyValuePair<Plan,Item[]>>();
  if(checkedPlans.Count>0){
   foreach(Plan plan in checkedPlans.OrderBy(x=>x.Name)){
    var ops=VisibleOps(plan).ToArray();
    if(ops.Length>0)jobs.Add(new KeyValuePair<Plan,Item[]>(plan,ops));
   }
  }
  if(jobs.Count==0){MessageBox.Show(checkedPlans.Count>0?"The checked table(s) have nothing safe to add right now. Current tables need no files, and Unknown or Review tables stay paused.":"Check at least one table first. Highlighting a table does not select it for copying.");return;}
  var skipped=checkedPlans.Where(x=>VisibleOps(x).Count==0).OrderBy(x=>x.Name).ToList();
  int totalFiles=jobs.Sum(j=>j.Value.Length);
  string paths=(skipped.Count>0?"SKIPPED, nothing safe to add for these checked table(s):\r\n"+String.Join(Environment.NewLine,skipped.Select(x=>"["+x.Status+"]  "+x.Name))+"\r\n\r\n":"")
   +(backup.Checked?"BACKUP IS ON. The entire shared PinMAME folder will be copied and verified first. That can take a while and use a lot of space.\r\n\r\n":"")
   +String.Join("\r\n\r\n",jobs.Select(j=>j.Key.Name+"\r\n"+String.Join(Environment.NewLine,j.Value.Select(i=>(i.From??i.Value)+"  ->  "+i.To))));
  using(var dialog=new Form{Text="Confirm additions to "+jobs.Count+" table(s)",Width=850,Height=500,StartPosition=FormStartPosition.CenterParent}){
   var ok=new Button{Text="Copy "+totalFiles+" files to "+jobs.Count+" table(s)",Dock=DockStyle.Bottom,Height=42,DialogResult=DialogResult.OK};
   var cancel=new Button{Text="Cancel",Dock=DockStyle.Bottom,Height=42,DialogResult=DialogResult.Cancel};
   dialog.Controls.Add(new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,Text=paths});
   dialog.Controls.Add(ok);dialog.Controls.Add(cancel);dialog.CancelButton=cancel;
   if(dialog.ShowDialog(this)!=DialogResult.OK)return;
  }
  string target=null;
  if(backup.Checked){
   using(var f=new FolderBrowserDialog{Description="Choose a separate backup location. Close VPX before continuing."}){
    if(f.ShowDialog()!=DialogResult.OK)return;
    target=f.SelectedPath;
   }
  }
  Lock(true);
  try{
   if(target!=null){
    string saved=engine.Backup(target,delegate(string msg){status.Text=msg;Application.DoEvents();});
    report+="\r\nVerified shared folder backup: "+saved+"\r\n";
    status.Text="Backup verified at "+saved;
   }
   int failed=0,done=0,existing=0;var log=new StringBuilder("\r\nCOPY RESULTS\r\n");
   foreach(var job in jobs){
    Plan p=job.Key;
    try{
     status.Text="Copying "+p.Name;Application.DoEvents();
     foreach(Item i in job.Value){string state=Engine.Apply(p,i);log.AppendLine(state+"   "+i.To);if(state=="Verified")done++;if(state=="Already exists")existing++;if(state=="Verified"||state=="Already exists"){p.Ops.Remove(i);if(!p.Present.Contains(i.To))p.Present.Add(i.To);}}
    }catch(Exception ex){failed++;log.AppendLine("STOPPED   "+p.Name+"   "+ex.Message);}
   }
   report+=log.ToString();checkedPlans.Clear();
   int needNow=engine.Plans.Count(x=>x.Status=="Ready"||x.Status=="Color"||x.Status=="Alias");
   summary=engine.Plans.Count+" tables in the kept scan. "+needNow+" still need something. No rescan needed.";
   Filter();
   status.Text=done+" files verified. "+existing+" already existed. "+failed+" tables stopped. Scan kept, no need to rescan. Save the report when you are done.";
  }catch(Exception ex){status.Text="Stopped. Save the report for details.";report+="\r\nStopped: "+ex.Message;throw;}finally{Lock(false);}
 }
 [STAThread] public static void Main(){Application.EnableVisualStyles();Application.Run(new Helper());}
}


