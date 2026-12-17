using System;
using System.IO;
using System.Reflection;
using System.Net;
using System.Net.Sockets;
namespace ScanFolder {
 internal static class Bundle {
    internal static byte[] Bytes(string key) {
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(key))
        using(var m=new MemoryStream()){s.CopyTo(m);return m.ToArray();}
    }
    internal static string Script(string name){return System.Text.Encoding.UTF8.GetString(Bytes(name));}
    static string temp;
    internal static string Loader(){
        if(temp==null){
            string dir=Path.Combine(Path.GetTempPath(),"ScanFolder-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var path=Path.Combine(dir,"WebView2Loader.dll");
            File.WriteAllBytes(path,Bytes(IntPtr.Size==8?"loader64":"loader32"));
            temp=dir;
            AppDomain.CurrentDomain.ProcessExit+=delegate {try {File.Delete(path); Directory.Delete(dir);}catch(IOException){} catch(UnauthorizedAccessException){}};
        }
        return temp;
    }
    internal static void Init(){
        AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender, ResolveEventArgs args){
            string n=new AssemblyName(args.Name).Name;
            return n=="Microsoft.Web.WebView2.Core" || n=="Microsoft.Web.WebView2.WinForms" ? Assembly.Load(Bytes(n)) : null;
        };
    }
    internal static string Address(string input){
        IPAddress a;
        if(!IPAddress.TryParse(input.Trim(),out a)||a.AddressFamily!=AddressFamily.InterNetwork||a.ToString()!=input.Trim())return null;
        var b=a.GetAddressBytes();
        if(b[0]!=10 && !(b[0]==192 && b[1]==168) && !(b[0]==172 && b[1]>=16 && b[1]<=31))return null;
        return "http://"+a+"/";
    }
 }
}
