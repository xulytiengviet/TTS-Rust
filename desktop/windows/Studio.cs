// SPDX-License-Identifier: Apache-2.0
// Tiny native Windows launcher. Browser renders the embedded offline Rust dashboard.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Windows.Forms;
[assembly:System.Reflection.AssemblyTitle("TTS-Rust Studio Local")]
[assembly:System.Reflection.AssemblyProduct("TTS-Rust Studio")]
[assembly:System.Reflection.AssemblyVersion("0.2.0.0")]
[assembly:System.Reflection.AssemblyFileVersion("0.2.0.0")]

internal static class Program {
    static readonly string Home=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Session=Path.Combine(Home,"studio-session.url");
    static readonly string LogPath=Path.Combine(Home,"studio.log");
    static readonly object LogGate=new object();
    static void Log(string text){
        lock(LogGate){try{
            if(File.Exists(LogPath)&&new FileInfo(LogPath).Length>1000000)File.Delete(LogPath);
            File.AppendAllText(LogPath,DateTime.Now.ToString("s")+" "+text+Environment.NewLine,new UTF8Encoding(false));
        }catch{}}
    }
    static bool ValidUrl(string str){
        Uri u;
        return Uri.TryCreate(str,UriKind.Absolute,out u)&&u.Scheme=="http"&&u.Host=="127.0.0.1"&&u.Port>0&&u.AbsolutePath=="/"&&u.Query==""&&u.UserInfo==""&&u.Fragment.Length==33&&u.Fragment.Skip(1).All(c=>Uri.IsHexDigit(c));
    }
    static void Browser(string url){
        if(!ValidUrl(url))throw new InvalidOperationException("Địa chỉ Studio không hợp lệ.");
        Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
    }
    [STAThread] static int Main(string[] args){
        if(args.Contains("--self-test"))return ValidUrl("http://127.0.0.1:1234/#0123456789abcdef0123456789abcdef")
            &&!ValidUrl("http://example.com:1234/#0123456789abcdef0123456789abcdef")?0:1;
        bool modelSmoke=args.Contains("--model-smoke"), smoke=modelSmoke||args.Contains("--headless-smoke");
        bool first;
        using(var mutex=new Mutex(true,@"Local\TTSRustStudioBrowser02",out first)){
            if(!first){
                if(smoke)return 2;
                try{Browser(File.ReadAllText(Session).Trim());return 0;}catch{MessageBox.Show("Studio đang khởi động. Hãy thử lại sau vài giây.","TTS-Rust");return 0;}
            }
            Process p=null;
            try {
                var exe=Path.Combine(Home,"vieneu.exe");
                if(!File.Exists(exe))throw new FileNotFoundException("Thiếu lõi Rust. Hãy cài lại.");
                var start=new ProcessStartInfo(exe,"studio --home ."){
                    WorkingDirectory=Home,UseShellExecute=false,CreateNoWindow=true,
                    RedirectStandardOutput=true,RedirectStandardError=true,
                    StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
                };
                foreach(string key in start.EnvironmentVariables.Keys.Cast<string>().ToArray()){
                    if(key.StartsWith("VIENEU_",StringComparison.OrdinalIgnoreCase)||key.StartsWith("HF_",StringComparison.OrdinalIgnoreCase)||key.Equals("HUGGING_FACE_HUB_TOKEN",StringComparison.OrdinalIgnoreCase)||key.Equals("ORT_DYLIB_PATH",StringComparison.OrdinalIgnoreCase))start.EnvironmentVariables.Remove(key);
                }
                p=new Process{StartInfo=start};
                string url=null;
                using(var signal=new ManualResetEventSlim(false)){
                    p.OutputDataReceived+=(s,e)=>{
                        if(e.Data!=null&&e.Data.StartsWith("STUDIO_URL=")){url=e.Data.Substring(11);try{signal.Set();}catch(ObjectDisposedException){}}
                    };
                    p.ErrorDataReceived+=(s,e)=>{if(!String.IsNullOrEmpty(e.Data))Log(e.Data);};
                    p.Start();p.BeginOutputReadLine();p.BeginErrorReadLine();
                    for(int n=0;n<200&&!signal.Wait(100);n++)if(p.HasExited)throw new IOException("Lõi Rust không khởi chạy. Xem studio.log.");
                    if(!ValidUrl(url))throw new IOException("Lõi Rust chưa sẵn sàng. Xem studio.log.");
                    if(smoke){
                        Smoke(url,modelSmoke);
                        Request(url,"/studio/quit","POST",null,null);
                    }else{
                        File.WriteAllText(Session,url,new UTF8Encoding(false));
                        Browser(url);
                    }
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }catch(Exception e){
                Log(e.ToString());
                if(!smoke)MessageBox.Show(e.Message,"TTS-Rust Studio",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return 3;
            }finally{
                try{if(File.Exists(Session))File.Delete(Session);}catch{}
                if(p!=null){try{if(!p.HasExited)p.Kill();}catch{}p.Dispose();}
            }
        }
    }
    static byte[] Request(string url,string path,string method,byte[] data,string contentType,bool auth=true){
        var u=new Uri(url);
        var req=(HttpWebRequest)WebRequest.Create(u.GetLeftPart(UriPartial.Authority)+path);
        req.Proxy=null;req.Method=method;req.Timeout=900000;req.ReadWriteTimeout=900000;req.AllowAutoRedirect=false;
        if(auth)req.Headers[HttpRequestHeader.Authorization]="Bearer "+u.Fragment.Substring(1);
        if(data==null && method=="POST")req.ContentLength=0;
        if(data!=null){req.ContentType=contentType;req.ContentLength=data.Length;using(var stream=req.GetRequestStream())stream.Write(data,0,data.Length);}
        using(var res=req.GetResponse())using(var s=res.GetResponseStream())using(var outStream=new MemoryStream()){s.CopyTo(outStream);return outStream.ToArray();}
    }
    static void Smoke(string url,bool model){
        var serializer=new JavaScriptSerializer{MaxJsonLength=32000000};
        var page=Encoding.UTF8.GetString(Request(url,"/","GET",null,null,false));
        if(!page.Contains("TTS-Rust Studio")||!page.Contains("studio.js"))throw new IOException("Dashboard HTML missing");
        if(Request(url,"/studio.js","GET",null,null,false).Length<1000)throw new IOException("Dashboard JS missing");
        try{Request(url,"/studio/status","GET",null,null,false);throw new IOException("Unauthorized local API exposed");}
        catch(WebException e){using(var r=(HttpWebResponse)e.Response){if(r==null||r.StatusCode!=HttpStatusCode.Unauthorized)throw;}}
        Request(url,"/v1/voices","GET",null,null);
        var status=serializer.Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(Request(url,"/studio/status","GET",null,null)));
        if(!model){Log("PASS: local UI, voice catalog, bearer auth");return;}
        if(!Convert.ToBoolean(status["ready"])){
            Request(url,"/studio/prepare","POST",null,null);
            var until=DateTime.UtcNow.AddMinutes(38);
            do{Thread.Sleep(5000);status=serializer.Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(Request(url,"/studio/status","GET",null,null)));if(!Convert.ToBoolean(status["downloading"]))break;}while(DateTime.UtcNow<until);
            if(!Convert.ToBoolean(status["ready"]))throw new IOException(Convert.ToString(status["message"]));
        }
        // Test actual model and validate PCM WAV by reading chunks, not fixed offsets.
        var req=Encoding.UTF8.GetBytes(serializer.Serialize(new{input="Xin chào! Đây là bản kiểm thử tổng hợp giọng nói tiếng Việt ngay trên máy tính. Chúc bạn một ngày tốt lành.",voice="hai_dang",response_format="wav",stream=false}));
        var audio=Request(url,"/v1/audio/speech","POST",req,"application/json");
        CheckWav(audio);File.WriteAllBytes(Path.Combine(Home,"model-smoke.wav"),audio);
        // Clone test uses the generated built-in voice sample, not a private recording.
        var id="ci-"+Guid.NewGuid().ToString("N");
        var clone=Encoding.UTF8.GetBytes(serializer.Serialize(new{name="CI synthetic sample",id=id,audio_base64=Convert.ToBase64String(audio),denoise=false,use_ref_codes=true}));
        Request(url,"/v1/voices/clone","POST",clone,"application/json");
        try{
            var cloned=Encoding.UTF8.GetBytes(serializer.Serialize(new{input="Xin chào, đây là kiểm thử giọng nhân bản.",voice=id,response_format="wav",stream=false}));
            CheckWav(Request(url,"/v1/audio/speech","POST",cloned,"application/json"));
        }finally{Request(url,"/v1/voices/"+id,"DELETE",null,null);}
        Log("PASS: actual CPU synthesis and saved clone synthesis at 48 kHz");
    }
    static void CheckWav(byte[] audio){
        using(var r=new BinaryReader(new MemoryStream(audio))){
            if(audio.Length<=9644||Id(r)!="RIFF")throw new IOException("Invalid WAV");r.ReadUInt32();if(Id(r)!="WAVE")throw new IOException("Invalid WAV");
            bool fmt=false,data=false;
            while(r.BaseStream.Position+8<=audio.Length){
                var id=Id(r);var length=r.ReadUInt32();long end=r.BaseStream.Position+length;
                if(end>audio.Length)throw new IOException("Truncated WAV");
                if(id=="fmt "){if(length<16||r.ReadUInt16()!=1||r.ReadUInt16()!=1||r.ReadUInt32()!=48000||r.ReadUInt32()!=96000||r.ReadUInt16()!=2||r.ReadUInt16()!=16)throw new IOException("Expected 48 kHz PCM mono");fmt=true;}
                if(id=="data"){if(length==0||length%2!=0)throw new IOException("Invalid WAV data");data=true;}
                r.BaseStream.Position=end+(length%2);
            }
            if(!fmt||!data)throw new IOException("WAV format or data missing");
        }
    }
    static string Id(BinaryReader r){return Encoding.ASCII.GetString(r.ReadBytes(4));}
}