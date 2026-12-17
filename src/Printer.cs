using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Web.Script.Serialization;
using System.Threading.Tasks;
namespace ScanFolder {
 internal sealed class Printer : Form {
    readonly ScanWindow owner;
    readonly TextBox ip=new TextBox{Text="192.168.1.50",Width=148};
    readonly Label state=new Label{AutoSize=false,Dock=DockStyle.Bottom,Height=42,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(12,0,0,0),BackColor=Color.FromArgb(230,245,242)};
    readonly WebView2 web=new WebView2{Dock=DockStyle.Fill};
    readonly Button connect=new Button{Text="连接首页",Width=100,Height=32};
    readonly Button fill=new Button{Text="填入 SMB 信息",Width=146,Height=32,ForeColor=Color.White,BackColor=Color.Teal,FlatStyle=FlatStyle.Flat};
    string origin;
    internal WebView2 View{get{return web;}}
    internal string StatusText{get{return state.Text;}}
    internal Printer(ScanWindow parent){
        owner=parent; Text="打印机管理  ·  ScanFolder 2.0"; Icon=parent.Icon;
        Font=new Font("Microsoft YaHei UI",10); BackColor=Color.White; StartPosition=FormStartPosition.CenterScreen;
        MinimumSize=new Size(850,540); Size=new Size(1230,820);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,Height=58,Padding=new Padding(9,9,0,0)};
        ip.Margin=new Padding(4,6,6,0);
        bar.Controls.AddRange(new Control[]{new Label{Text="打印机 IP",AutoSize=true,Margin=new Padding(4,8,4,0)},ip,connect,fill,
            new Label{Text="仅限可信局域网   ·   HTTP 明文连接",AutoSize=true,Margin=new Padding(16,8,0,0)}});
        Controls.Add(web);Controls.Add(state);Controls.Add(bar);
        fill.Enabled=false; connect.Click+=delegate{Connect();};fill.Click+=async delegate{await Fill();};
        ip.TextChanged+=delegate {fill.Enabled=false;state.Text="请确认打印机 IP 后点击「连接首页」。";};
        Shown+=async delegate{await StartBrowser();};
    }
    static bool initialized;
    async Task StartBrowser(){
        connect.Enabled=false; state.Text="正在启动内置浏览器…";
        try{
            if(!initialized){CoreWebView2Environment.SetLoaderDllFolderPath(Bundle.Loader());initialized=true;}
            string data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ScanFolder","WebView2");
            var env=await CoreWebView2Environment.CreateAsync(null,data,new CoreWebView2EnvironmentOptions("--enable-blink-features=XSLT"));
            var options=env.CreateCoreWebView2ControllerOptions();
            options.IsInPrivateModeEnabled=true;
            await web.EnsureCoreWebView2Async(env,options);
            if(IsDisposed)return;
            var core=web.CoreWebView2;
            core.Settings.IsPasswordAutosaveEnabled=false;
            core.Settings.IsGeneralAutofillEnabled=false;
            core.Settings.AreDefaultContextMenusEnabled=false;
            core.Settings.AreDevToolsEnabled=false;
            core.Settings.IsWebMessageEnabled=false;
            core.Settings.AreHostObjectsAllowed=false;
            core.NewWindowRequested+=(s,e)=>e.Handled=true;
            core.DownloadStarting+=(s,e)=>e.Cancel=true;
            core.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
            core.NavigationStarting+=(s,e)=>{fill.Enabled=false;if(!Allowed(e.Uri)){e.Cancel=true;state.Text="已阻止跳转到其他站点。";}};
            core.FrameNavigationStarting+=(s,e)=>{if(!Allowed(e.Uri)&&e.Uri!="about:blank"&&e.Uri!="about:srcdoc")e.Cancel=true;};
            core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
            core.WebResourceRequested+=(s,e)=>{
                var u=e.Request.Uri;
                if(!Allowed(u)&&!u.StartsWith("data:")&&!u.StartsWith("about:"))
                    e.Response=env.CreateWebResourceResponse(null,403,"Blocked","");
            };
            core.NavigationCompleted+=async(s,e)=>{
                if(!e.IsSuccess){state.Text="无法打开打印机，请检查网络和 IP。"+e.WebErrorStatus;return;}
                try{
                    var url=core.Source;
                    if(!Allowed(url))return;
                    var xml=await web.ExecuteScriptAsync("document.contentType.includes('xml') && typeof XSLTProcessor==='undefined'");
                    if(xml=="true"){state.Text="当前 WebView2 无法转换 XSLT，请改用兼容浏览器。";return;}
                    if(url==origin+"wcd/a_abbr.xml"){
                        await web.ExecuteScriptAsync(Bundle.Script("edit.js").Replace("http://192.168.1.50/",origin));
                    }
                    if(core.Source!=url)return;
                    fill.Enabled=origin==Bundle.Address(ip.Text);
                    state.Text="已打开 "+new Uri(url).Host+"   ·   登录管理员 → 目的地注册 → 通讯簿 → 新注册 → SMB，勾选主机名称后点击「填入 SMB 信息」。";
                }catch(Exception){if(!IsDisposed)state.Text="页面正在切换，请等待加载完成。";}
            };
            connect.Enabled=true;Connect();
        }catch(Exception ex){if(!IsDisposed)state.Text="浏览器启动失败，请检查 WebView2 Runtime。"+ex.Message;}
    }
    bool Allowed(string url){return origin!=null && url.StartsWith(origin,StringComparison.OrdinalIgnoreCase);}
    void Connect(){
        var address=Bundle.Address(ip.Text);
        if(address==null){state.Text="请输入局域网 IPv4 地址，例如 192.168.1.50。";return;}
        fill.Enabled=false;origin=address;state.Text="正在连接 "+ip.Text+" …";
        web.CoreWebView2.Navigate(origin);
    }
    internal static string FillScript(string[] values){
        return Bundle.Script("fill.js")+"("+new JavaScriptSerializer().Serialize(values)+")";
    }
    async Task Fill(){
        try{
            if(!Allowed(web.CoreWebView2.Source)||origin!=Bundle.Address(ip.Text))return;
            var r=owner.Current();
            var fields=new[]{owner.DisplayNameBox.Text.Trim(),r.Host,r.Share,r.User};
            if(Array.Exists(fields,String.IsNullOrWhiteSpace)){state.Text="请先回到助手填全打印机显示名称、电脑名称、共享名称和扫描账号。";return;}
            var result=await web.ExecuteScriptAsync(FillScript(fields));
            state.Text=result=="\"ok\""?"已填入四项，尚未保存。请核对「输入主机名称」已勾选，手动输入扫描账号密码并确认。":
              result=="\"occupied\""?"表单已有内容或不可用，已停止填写。":
              result=="\"length\""?"有字段超过打印机长度限制，请缩短后重试。":"请进入新注册的空白 SMB 表单，再核对字段。";
        }catch(Exception){state.Text="无法填写，请检查当前表单。";}
    }
 }
}
