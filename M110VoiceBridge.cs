using System.IO;
using System;
using System.Runtime.InteropServices;
using P=System.IntPtr;
using M=System.Runtime.InteropServices.Marshal;
using System.Windows.Forms;
using System.Threading;
using System.Drawing;
using System.Diagnostics;
using Microsoft.Win32;
using System.Security.Cryptography;
[assembly:System.Reflection.AssemblyTitle("M110 语音桥")]
[assembly:System.Reflection.AssemblyVersion("1.1.0.0")]
class Probe {
const string lib="libusb-1.0.dll";
[DllImport(lib)]static extern int libusb_init(out P ctx);
[DllImport(lib)]static extern P libusb_get_device_list(P ctx,out P list);
[DllImport(lib)]static extern int libusb_get_device_descriptor(P dev,[Out]byte[] buf);
[DllImport(lib)]static extern int libusb_get_active_config_descriptor(P dev,out P cfg);
[DllImport(lib)]static extern void libusb_free_config_descriptor(P cfg);
[DllImport(lib)]static extern void libusb_free_device_list(P list,int unref);
[DllImport(lib)]static extern void libusb_exit(P ctx);
[DllImport(lib)]static extern int libusb_open(P dev,out P h);
[DllImport(lib)]static extern void libusb_close(P h);
[DllImport(lib)]static extern int libusb_claim_interface(P h,int index);
[DllImport(lib)]static extern int libusb_release_interface(P h,int index);
[DllImport(lib)]static extern int libusb_interrupt_transfer(P h,byte ep,[In,Out]byte[] buffer,int size,out int actual,uint timeout);
static bool Send(P h,bool start){
byte[] b=start?new byte[]{254,38,2,1,0,0,0,0,81,83,125,82}:new byte[]{254,39,3,0,0,0,0};
int n;
int rc=libusb_interrupt_transfer(h,4,b,b.Length,out n,400);
Console.WriteLine("{0} rc={1} bytes={2}",start?"START":"STOP",rc,n);
return rc==0&&n==b.Length;
}
static volatile bool cancel;
const string dll="mspeech_device.dll";
[DllImport(dll)]static extern void mspeech_pcm_construct(P v);
delegate int Init(P v,int mode,int channels);
delegate int Decode(P v,byte[] src,[Out] short[] pcm,out ushort n);
delegate void End(P v);
static T Fn<T>(int slot){return (T)(object)M.GetDelegateForFunctionPointer(M.ReadIntPtr(v,slot*8),typeof(T));}
static P v;
static Decode decode;
static short[] Frame(byte[] b){
 if(b.Length<53||b[0]!=254||b[2]!=160||BitConverter.ToInt32(b,3)!=42||b[7]!=2||b[8]!=0)return null;
 byte[] src=new byte[64];Array.Copy(b,9,src,0,40);
 short[] dst=new short[1024];ushort n;
 if(decode(v,src,dst,out n)!=1||n!=320)throw new Exception("解码器未返回 320 个采样点");
 return dst;
}
static void Verify(string file,string w1,string w2){
 int group=-1,matched=0,frames=0;
 byte[][] wav={File.ReadAllBytes(w1),File.ReadAllBytes(w2)};
 int[] pos={44,44};
 using(var r=new BinaryReader(File.OpenRead(file))){
 r.BaseStream.Position=24;
 while(r.BaseStream.Position+16<=r.BaseStream.Length){
 r.ReadInt64();int n=r.ReadInt32();r.ReadInt32();if(n<27||n>65535)throw new Exception("数据包长度错误");
 byte[] pkt=r.ReadBytes(n);if(pkt.Length!=n)break;
 int h=BitConverter.ToUInt16(pkt,0);
 if(pkt[21]==4&&n-h==12&&pkt[h+2]==2)group++;
 if(pkt[21]!=131||n-h!=53)continue;
 byte[] b=new byte[53];Array.Copy(pkt,h,b,0,53);
 var x=Frame(b);if(x==null)continue;frames++;
 for(int i=0;i<320&&pos[group]<wav[group].Length;i++,pos[group]+=2){
 if(x[i]!=BitConverter.ToInt16(wav[group],pos[group]))throw new Exception("PCM 不匹配");
 matched++;
 }
 }}
 if(group!=1||matched!=107840||frames!=343)throw new Exception("测试样本不完整");
 Console.WriteLine("PASS 343 frames / 107840 samples exact");
}
class Cable:IDisposable{
 [DllImport("winmm.dll")]static extern int waveOutGetNumDevs();
 [DllImport("winmm.dll",CharSet=CharSet.Unicode)]static extern int waveOutGetDevCapsW(P id,[Out] byte[] caps,int size);
 [DllImport("winmm.dll")]static extern int waveOutOpen(out P handle,int id,byte[] fmt,P cb,P user,int flags);
 [DllImport("winmm.dll")]static extern int waveOutPrepareHeader(P h,P header,int size);
 [DllImport("winmm.dll")]static extern int waveOutUnprepareHeader(P h,P header,int size);
 [DllImport("winmm.dll")]static extern int waveOutWrite(P h,P header,int size);
 [DllImport("winmm.dll")]static extern int waveOutReset(P h);
 [DllImport("winmm.dll")]static extern int waveOutClose(P h);
 static void Check(int rc){if(rc!=0)throw new Exception("waveOut 错误 "+rc);}
 P h;
 P[] ring=new P[24];int next;
 public Cable(){
 int id=-1;
 for(int i=0;i<waveOutGetNumDevs();i++){
 byte[] c=new byte[84];if(waveOutGetDevCapsW((P)i,c,c.Length)!=0)continue;
 string name=System.Text.Encoding.Unicode.GetString(c,8,64).TrimEnd('\0');
 if(name.StartsWith("CABLE Input (VB-Audio",StringComparison.OrdinalIgnoreCase)){id=i;Console.WriteLine(name);break;}
 }
 if(id<0)throw new Exception("未发现 CABLE Input。请检查 VB-CABLE 驱动。不会使用扬声器。");
 byte[] fmt={1,0,1,0,128,62,0,0,0,125,0,0,2,0,16,0,0,0};
 Check(waveOutOpen(out h,id,fmt,P.Zero,P.Zero,0));
 try{for(int i=0;i<ring.Length;i++){
 P p=ring[i]=M.AllocHGlobal(688);M.Copy(new byte[688],0,p,688);
 M.WriteIntPtr(p,p+48);M.WriteInt32(p,8,640);
 Check(waveOutPrepareHeader(h,p,48));
 }}catch{Dispose();throw;}
 }
 public void Write(short[] x){
 P p=ring[next];if((M.ReadInt32(p,24)&16)!=0)throw new Exception("音频设备缓冲区已满");
 M.Copy(x,0,p+48,320);Check(waveOutWrite(h,p,48));next=(next+1)%ring.Length;
 }
 public void Dispose(){if(h==P.Zero)return;waveOutReset(h);foreach(P p in ring)if(p!=P.Zero&&waveOutUnprepareHeader(h,p,48)==0)M.FreeHGlobal(p);waveOutClose(h);h=P.Zero;}
}
[DllImport("user32.dll")]static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr info);
[DllImport("user32.dll")]static extern short GetAsyncKeyState(int vk);
static bool held;
static void Release(){if(held){keybd_event(0xA3,0x1D,3,UIntPtr.Zero);held=false;}}
static void Press(){
 if((GetAsyncKeyState(0x11)&32768)!=0)throw new Exception("请先松开 Ctrl");
 held=true;keybd_event(0xA3,0x1D,1,UIntPtr.Zero);
}
static Cable cable;
static void Test(P h){
 int rc=libusb_claim_interface(h,1);
 if(rc!=0)throw new Exception("接口不可用 "+rc);
 bool active=false;
 status="已就绪 · 按住语音键说话";
 try{
 Console.WriteLine("就绪。已联动微信输入法右 Ctrl。按住鼠标语音键说话，松开停止。Esc 退出。单次最多 90 秒。不保存录音。");
 var timer=System.Diagnostics.Stopwatch.StartNew();
 long since=0,last=0;int frames=0,peak=0;
 byte[] b=new byte[64];
 while(!cancel&&!pause){

 if(active&&timer.ElapsedMilliseconds-since>=90000){Console.WriteLine("超时停止");break;}
 int n;rc=libusb_interrupt_transfer(h,131,b,64,out n,80);
 if(rc==-7){if(active&&timer.ElapsedMilliseconds-last>1600)throw new Exception("音频中断，已停止。");continue;}
 if(rc!=0)throw new Exception("USB 读取失败 "+rc);
 if(n==16&&b[0]==254&&b[2]==9&&b[3]==5&&b[7]==1){
 if(!active&&b[8]==1){
 Press();status="正在听写";active=true;frames=peak=0;since=last=timer.ElapsedMilliseconds;
 if(!Send(h,true))throw new Exception("启动失败");
 }else if(active&&b[8]==0){
 if(!Send(h,false))throw new Exception("停止失败");
 active=false;System.Threading.Thread.Sleep(220);Release();status="已就绪 · 上次 "+(frames*.02).ToString("F1")+" 秒";Console.WriteLine("本次已送出 {0} 帧，{1:F2} 秒",frames,frames*.02);
 }}
 if(active&&frames==0&&timer.ElapsedMilliseconds-since>2500)throw new Exception("未收到音频");if(n==53){
 short[] x=Frame(b);if(x==null||!active)continue;
 last=timer.ElapsedMilliseconds;cable.Write(x);
 for(int j=0;j<320;j++)peak=Math.Max(peak,Math.Abs((int)x[j]));
 if(++frames%25==0){Console.WriteLine("音频 {0:F1}s 峰值 {1}",frames*.02,peak);peak=0;}
 }
 }
 }finally{Release();if(active&&!Send(h,false))Console.WriteLine("停止失败，请关闭再打开鼠标电源。");libusb_release_interface(h,1);}
}
const string Name="M110 语音桥",Id="M110VoiceBridge";
const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run",Prefs=@"Software\M110VoiceBridge",UnKey=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\M110VoiceBridge";
static string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Id);
static string exe=Path.Combine(folder,Id+".exe");
static string self=Application.ExecutablePath;
static string quote(string path){return "\""+path+"\"";}
static string cmd=quote(exe)+" --tray";
static volatile string status="检查设备中";
static volatile bool pause;
static NotifyIcon tray;
static AutoResetEvent wake=new AutoResetEvent(false);
static Thread worker;
static string aid;
static bool VerifyHash(string f,string expected){
 if(!File.Exists(f))return false;
 using(var sha=SHA256.Create())using(var s=File.OpenRead(f))return BitConverter.ToString(sha.ComputeHash(s)).Replace("-","")==expected;
}
[DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
static extern P LoadLibraryEx(string path,P reserved,uint flags);
static bool loaded;
static string runtime=Path.Combine(folder,"Runtime-5129");
const string Installer="Assistant5_5.1.2.9_x64-setup.exe";
const string setupHash="64232487D89EEE49509AABCDE023A44948C37E681EBA4C96CBD57B6C95A9A607";
static string[] names={lib,dll,"VCRUNTIME140.dll","VCRUNTIME140_1.dll","WinUSBInstallation.inf","WinUSBInstallation.cat"};
static int[] offsets={48904355,86918620,48290002,48424878,70036959,70040797};
static string[] hashes={
"A38F5CB155EB854B28B8AAB4638A2F60DD942C23AAC3192DB62FD8561A2A80BE",
"11666FBF4A9BF36D1709840961C9290D7DFA364004D60790D6270D37B280641E",
"1C144BD8CFA2F8A2B70BF000BCA369FC501E53DDA642B0CEF9F8CCC850B733ED",
"A7146C08F89FE5B04541AB507CDB59FF7B44534D4BA3C668A426C6450A03434E",
"4ABDEC1082640F337287DB627B197730AAED79444485980572219612A2C9186E",
"AA28B0BA67DD8F8A78EADF5EC99CC21A84746CA65ECD31404EC3572FFCA4F435"};
static bool Complete(){
 for(int i=0;i<names.Length;i++)if(!VerifyHash(Path.Combine(runtime,names[i]),hashes[i]))return false;
 return true;
}
static void Import(string file){
 using(var input=File.OpenRead(file))
 using(var sha=SHA256.Create()){
 if(input.Length!=39148392||BitConverter.ToString(sha.ComputeHash(input)).Replace("-","")!=setupHash)
 throw new Exception("安装包版本或校验值不符。仅支持官方 "+Installer+"，不会运行该文件。");
 input.Position=68096+28;
 var props=new BinaryReader(input).ReadBytes(5);
 var decoder=new SevenZip.Compression.LZMA.Decoder();
 decoder.SetDecoderProperties(props);
 using(var data=new MemoryStream(117000000)){
 decoder.Code(input,data,39066954-33,116631900,null);
 var bytes=data.GetBuffer();
 Directory.CreateDirectory(runtime);
 for(int i=0;i<names.Length;i++){
 int pos=offsets[i],size=BitConverter.ToInt32(bytes,pos);
 if(BitConverter.ToString(sha.ComputeHash(bytes,pos+4,size)).Replace("-","")!=hashes[i])throw new Exception("组件校验失败 "+names[i]);
 string f=Path.Combine(runtime,names[i]);
 if(VerifyHash(f,hashes[i]))continue;
 string t=f+"."+Guid.NewGuid().ToString("N");
 using(var output=new FileStream(t,FileMode.CreateNew,FileAccess.Write))output.Write(bytes,pos+4,size);
 if(File.Exists(f))File.Replace(t,f,null);else File.Move(t,f);
 }
 }}
}
static bool Prepare(){
 if(Complete())return true;
 string candidate=Path.Combine(Path.GetDirectoryName(self),Installer);
 if(!File.Exists(candidate))candidate=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads",Installer);
 if(!File.Exists(candidate)){
 var ans=MessageBox.Show("需要官方 "+Installer+"，只读取文件，无需安装。\n\n是：打开讯飞官网下载 Windows x64 安装包，下载后在文件选择框中选中它。\n否：直接选择本机已有安装包。",Name,MessageBoxButtons.YesNoCancel);
 if(ans==DialogResult.Cancel)return false;
 if(ans==DialogResult.Yes)Process.Start("https://mouse.iflytek.com/#/download");
 using(var dlg=new OpenFileDialog()){dlg.Title="选择官方讯飞安装包（不运行）";dlg.Filter="Windows 安装包|*.exe";if(dlg.ShowDialog()!=DialogResult.OK)return false;candidate=dlg.FileName;}
 }
 if(MessageBox.Show("从以下文件导入本机运行组件？\n"+candidate+"\n\n请确认已获准使用该软件。程序仅解包和校验，不安装或启动讯飞助手。需要约 5 MB 磁盘空间。",Name,MessageBoxButtons.OKCancel)!=DialogResult.OK)return false;
 Cursor.Current=Cursors.WaitCursor;try{Import(candidate);}finally{Cursor.Current=Cursors.Default;}return true;
}
static void Libraries(){
 if(loaded)return;
 if(!Complete())throw new Exception("组件不完整，请重新运行语音桥安装包");
 foreach(int i in new int[]{2,3,0,1}){
 if(LoadLibraryEx(Path.Combine(runtime,names[i]),P.Zero,0x900)==P.Zero)throw new Exception("无法加载 "+names[i]+"，错误 "+M.GetLastWin32Error());
 }
 loaded=true;
}

static void WithDecoder(Action run){
 Libraries();v=M.AllocHGlobal(32);bool ok=false;
 try{mspeech_pcm_construct(v);ok=Fn<Init>(1)(v,1,1)==1;
 if(!ok)throw new Exception("解码器初始化失败");decode=Fn<Decode>(2);run();}
 finally{if(ok)Fn<End>(3)(v);M.FreeHGlobal(v);v=P.Zero;}
}
static void Connect(bool check){
 P ctx,list;if(libusb_init(out ctx)!=0)throw new Exception("USB 初始化失败");
 try{
 long n=libusb_get_device_list(ctx,out list).ToInt64();
 if(n<0)throw new Exception("无法枚举 USB");
 try{
 P dev=P.Zero;
 for(int i=0;i<n;i++){P d=M.ReadIntPtr(list,i*8);byte[] b=new byte[18];
 if(libusb_get_device_descriptor(d,b)!=0||BitConverter.ToUInt32(b,8)!=0x66982480)continue;
 if(dev!=P.Zero)throw new Exception("请只连接一只 M110 接收器");dev=d;}
 if(dev==P.Zero)throw new Exception("等待 M110 USB 接收器");
 P h;int rc=libusb_open(dev,out h);
 if(rc!=0)throw new Exception(rc==-3?"接口被占用，请退出讯飞助手或旧版桥接程序":"无法打开 USB "+rc);
 try{if(check){int r=libusb_claim_interface(h,1);if(r!=0)throw new Exception("无法使用接口 1");libusb_release_interface(h,1);}else Test(h);}finally{libusb_close(h);}
 }finally{libusb_free_device_list(list,1);}
 }finally{libusb_exit(ctx);}
}
static void Loop(){
 while(!cancel){
 try{if(pause)status="已暂停";else WithDecoder(delegate{using(cable=new Cable()){Connect(false);}});}
 catch(Exception e){status=e.Message;}
 finally{Release();}
 if(!cancel)wake.WaitOne(4000);
 }
}
static bool Auto(){
 using(var k=Registry.CurrentUser.OpenSubKey(RunKey))return k!=null&&(string)k.GetValue(Id)==cmd;
}
static void SetAuto(bool on){
 using(var k=Registry.CurrentUser.CreateSubKey(RunKey))
 using(var p=Registry.CurrentUser.CreateSubKey(Prefs)){
 string a=k.GetValue("Assistant5") as string;if(a!=null&&a.EndsWith("Assistant5.exe --auto-start",StringComparison.OrdinalIgnoreCase))aid=a.Substring(0,a.Length-" --auto-start".Length);
 if(on){
 if(a!=null&&aid!=null&&(a.Equals(aid+" --auto-start",StringComparison.OrdinalIgnoreCase)||a.Equals(quote(aid)+" --auto-start",StringComparison.OrdinalIgnoreCase))){
 p.SetValue("SavedStartup",a);p.Flush();k.DeleteValue("Assistant5",false);}
 k.SetValue(Id,cmd);
 }else{
 if((string)k.GetValue(Id)==cmd)k.DeleteValue(Id,false);
 string saved=p.GetValue("SavedStartup") as string;
 if(saved!=null&&a==null&&File.Exists(saved.Replace(" --auto-start","").Trim((char)34)))k.SetValue("Assistant5",saved);
 p.DeleteValue("SavedStartup",false);
 }
 }}
static void Install(bool local){
 using(var c=new Cable()){}
 if(!local&&MessageBox.Show("安装至当前用户并登录自启？\n\n将备份并替换匹配的讯飞助手启动项，卸载时恢复。请退出讯飞助手。\n微信输入法 → 语音输入 → 麦克风选择 CABLE Output，按住说话选择右 Ctrl，开启全局快捷键。\n\n仅在按键时向虚拟线缆发送声音。请勿同时启用其他使用右 Ctrl 的听写工具。",Name,MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
 if(!local&&!Prepare())return;WithDecoder(delegate{});Directory.CreateDirectory(folder);
 if(!self.Equals(exe,StringComparison.OrdinalIgnoreCase)){
 if(File.Exists(exe)&&Array.Exists(Process.GetProcessesByName(Id),p=>p.Id!=Process.GetCurrentProcess().Id))throw new Exception("请先在托盘退出已安装的语音桥。");
 File.Copy(self,exe,true);}
 using(var u=Registry.CurrentUser.CreateSubKey(UnKey)){
 u.SetValue("DisplayName",Name);u.SetValue("DisplayVersion","1.1.0");u.SetValue("DisplayIcon",exe);u.SetValue("InstallLocation",folder);u.SetValue("UninstallString",quote(exe)+" --remove");}
 SetAuto(true);
 Process.Start(exe,"--tray");
}
static void Remove(){
 if(MessageBox.Show("卸载语音桥并恢复之前的讯飞启动项？\n卸载后请将微信输入法麦克风改回原设备。",Name,MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
 bool made;
 using(var ev=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\M110VBStop",out made)){
 ev.Set();Thread.Sleep(1200);
 SetAuto(false);
 Registry.CurrentUser.DeleteSubKeyTree(UnKey,false);Registry.CurrentUser.DeleteSubKeyTree(Prefs,false);
 if(self.Equals(exe,StringComparison.OrdinalIgnoreCase)){
 string tmp=Path.Combine(Path.GetTempPath(),"M110Remove-"+Guid.NewGuid().ToString("N")+".exe");
 File.Copy(self,tmp);Process.Start(tmp,"--cleanup "+Process.GetCurrentProcess().Id);}
 }}
static void Cleanup(int id){
 try{Process.GetProcessById(id).WaitForExit(5000);}catch(ArgumentException){}
 for(int i=0;i<20;i++){try{File.Delete(exe);break;}catch(IOException){Thread.Sleep(300);}}
 if(Directory.Exists(runtime)){foreach(string f in names)File.Delete(Path.Combine(runtime,f));if(Directory.GetFileSystemEntries(runtime).Length==0)Directory.Delete(runtime);}if(Directory.Exists(folder)&&Directory.GetFileSystemEntries(folder).Length==0)Directory.Delete(folder);
}
static void ShowTray(){
 bool first;
 using(var mutex=new Mutex(true,@"Local\M110VB",out first)){
 if(!first){MessageBox.Show("已在运行，请右击任务栏通知区域的麦克风图标。",Name);return;}
 using(var ev=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\M110VBStop"))
 using(tray=new NotifyIcon())
 using(var menu=new ContextMenuStrip())
 using(var clock=new System.Windows.Forms.Timer()){
 var label=menu.Items.Add("检查设备中");label.Enabled=false;
 menu.Items.Add(new ToolStripSeparator());
 var toggle=menu.Items.Add("暂停");
 toggle.Click+=delegate{pause=!pause;toggle.Text=pause?"恢复":"暂停";wake.Set();};
 var aut=new ToolStripMenuItem("登录时启动");menu.Items.Add(aut);aut.Checked=Auto();
 aut.Click+=delegate{SetAuto(!Auto());aut.Checked=Auto();};
 EventHandler help=delegate{MessageBox.Show(status+"\n\n1. 无需安装讯飞助手。如已安装，请退出助手。\n2. 微信输入法 → 语音输入，选择 CABLE Output、右 Ctrl 按住说话，启用全局快捷键。\n3. 在文本框按住鼠标语音键，出现听写浮窗后再讲话，松开结束。每次最长 90 秒。\n\n语音桥不保存录音。卸载请到 Windows 已安装的应用。",Name);};
 menu.Items.Add("设置说明",null,help);tray.DoubleClick+=help;
 menu.Items.Add("打开驱动文件夹",null,delegate{if(Directory.Exists(runtime))Process.Start(runtime);});menu.Items.Add("退出",null,delegate{Application.ExitThread();});
 tray.ContextMenuStrip=menu;tray.Icon=Icon.ExtractAssociatedIcon(self);tray.Text=Name;tray.Visible=true;
 worker=new Thread(Loop);worker.IsBackground=true;worker.Start();
 clock.Interval=300;clock.Tick+=delegate{
 if(ev.WaitOne(0)){Application.ExitThread();return;}
 string s=status;label.Text=s;string t=Name+" · "+s;tray.Text=t.Substring(0,Math.Min(60,t.Length));};
 clock.Start();
 try{Application.Run();}finally{cancel=true;wake.Set();worker.Join(2200);Release();tray.Visible=false;}
 }}
}
[STAThread]static void Main(string[] args){
 Application.EnableVisualStyles();
 string mode=args.Length==0?"":args[0];
 try{
 if(mode=="--import"&&args.Length==2){Import(args[1]);WithDecoder(delegate{});return;}if(mode=="--remove"){Remove();return;}
 if(mode=="--cleanup"&&args.Length==2){Cleanup(int.Parse(args[1]));return;}
 if(mode=="--verify"&&args.Length==4){WithDecoder(delegate{Verify(args[1],args[2],args[3]);});return;}
 if(mode=="--check"){WithDecoder(delegate{using(var c=new Cable()){Connect(true);}});return;}
 if(mode=="--tray"||mode==""&&self.Equals(exe,StringComparison.OrdinalIgnoreCase)&&Complete()){ShowTray();return;}
 Install(mode=="--local");
 }catch(Exception e){Environment.ExitCode=1;if(mode==""||mode=="--remove")MessageBox.Show(e.Message+"\n\n请检查官方安装包版本、VB-CABLE 和使用说明。",Name);}
}
}



