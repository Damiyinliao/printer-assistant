using System;
using System.Drawing;
using System.Windows.Forms;
using System.Linq;
using System.Net;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.ComponentModel;
[assembly: AssemblyTitle("扫描到电脑")]
[assembly: AssemblyDescription("本机 SMB 扫描共享助手")]
[assembly: AssemblyProduct("扫描到电脑 · 便携版")]
[assembly: AssemblyVersion("1.3.0.0")]
namespace ScanFolder {
    internal static class Program {
        [STAThread]
        static int Main(string[] args) {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try {
                if (args.Length == 2 && args[0] == "--create-account") {
                    if (!Sharing.IsAdmin || !Accounts.ValidName(args[1])) return 2;
                    using (var dialog = new AccountDialog(args[1], Accounts.Create))
                        return dialog.ShowDialog() == DialogResult.OK ? 0 : 1;
                }
                if (args.Length == 5 && args[0] == "--review") {
                    if (!Sharing.IsAdmin) return 2;
                    var req = new Request(args[1],args[2],args[3],args[4]);
                    return Review(req,null) ? 0 : 1;
                }
                using (var ui = new ScanWindow()) Application.Run(ui);
                return 0;
            } catch (Exception e) {
                MessageBox.Show(e.Message,"扫描到电脑", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 2;
            }
        }
        internal static bool Review(Request req, IWin32Window owner) {
            var plan = Sharing.Inspect(req);
            if (plan.Steps.Length == 0) return true;
            string note = "仅配置本机 " + Dns.GetHostName() + "\r\n接收目录    " + req.Folder +
                "\r\n共享名称（打印机文件路径）    " + req.Share + "\r\n扫描账号    " + req.Account +
                "\r\n\r\n• " + String.Join("\r\n• ",plan.Steps);
            if (!Sharing.Same(req.Host,Dns.GetHostName())) note += "\r\n\r\n填写的是别名 " + req.Host + "，请确认它指向本机。";
            if (MessageBox.Show(owner,note,"确认配置本机共享", MessageBoxButtons.OKCancel,
                MessageBoxIcon.Question,MessageBoxDefaultButton.Button2) != DialogResult.OK) return false;
            Sharing.Apply(req,plan);
            return true;
        }
    }
    internal sealed class ScanWindow : Form {
        static readonly Color Ink = Color.FromArgb(19,47,58), Subtle = Color.FromArgb(68,91,103),
            Teal = Color.FromArgb(0,104,99), Sea = Color.FromArgb(230,245,242);
        internal readonly TextBox HostBox, PathBox, ShareBox, DisplayNameBox;
        internal readonly ComboBox UserBox;
        internal readonly Label Hint, Status, AccountHint;
        Accounts accounts;
        internal readonly Button ResetHost, CheckButton;
        readonly string local = Dns.GetHostName();
        readonly string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        internal ScanWindow(Accounts initial = null) {
            Text = "扫描到电脑  ·  SMB 共享助手";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(700,660);
            BackColor = Color.White;
            Font = new Font("Microsoft YaHei UI",10);
            ForeColor = Ink;
            var title = Caption("扫描到电脑",28,15,365,42);
            title.Font = new Font(Font.FontFamily,18,FontStyle.Bold);
            var badge = Caption("SMB   /   便携版 1.3",504,22,166,29);
            badge.TextAlign = ContentAlignment.MiddleCenter;
            badge.ForeColor = Teal; badge.BackColor = Sea;
            Caption("本机  " + local + "     ·     配置本机账号和共享，不修改电脑名称和打印机设置",30,58,640,28).ForeColor = Subtle;
            HostBox = Field("电脑名称",local,106,true);
            Caption("扫描账号",30,149,185,28);
            accounts = initial ?? Accounts.Read();
            UserBox = new ComboBox { DropDownStyle=ComboBoxStyle.DropDown, AccessibleName="扫描账号" };
            UserBox.SetBounds(220,150,326,27); Controls.Add(UserBox);
            UserBox.Items.AddRange(accounts.Available);
            UserBox.Text=accounts.Preferred;
            AccountHint = Caption("",30,178,640,28);
            ActionButton("新建账号…",560,147,110,32,false,delegate { CreateAccount(); });
            PathBox = Field("接收文件夹",Path.Combine(desktop,"scan2"),219,true);
            ShareBox = Field("共享名称（打印机文件路径）","scan2",263,false);
            ResetHost = ActionButton("用本机名",560,103,110,32,false,delegate { HostBox.Text = local; });
            ActionButton("选择文件夹",560,216,110,32,false,delegate { Browse(); });
            Caption("打印机端填写参考",30,307,170,27).Font = new Font(Font,FontStyle.Bold);
            var help = Caption("目的地注册  ›  通讯簿  ›  新注册  ›  SMB",205,307,465,27);
            help.TextAlign = ContentAlignment.MiddleRight; help.ForeColor = Subtle;
            DisplayNameBox = Field("打印机显示名称","",347,false);
            DisplayNameBox.Width = 264;
            DisplayNameBox.MaxLength = 24;
            Caption("如「技术2」，最多 24 字",496,346,174,28).ForeColor = Subtle;
            Hint = Caption("",30,387,640,128);
            Hint.Padding = new Padding(15,0,12,0); Hint.BackColor = Sea;
            Status = Caption("",30,520,640,69);
            Status.AutoEllipsis = true;
            foreach (var box in new Control[]{HostBox,UserBox,PathBox,ShareBox,DisplayNameBox}) box.TextChanged += delegate { RefreshHint(); };
            UserBox.DropDown += delegate { ReloadAccounts(Accounts.Read(),UserBox.Text); };
            RefreshHint();
            CheckButton = ActionButton("仅检查",30,595,103,39,false,delegate { CheckOrApply(false); });
            ActionButton("复制填写信息",145,595,141,39,false,delegate {
                try { Clipboard.SetText(PrinterSummary()); Notify("已复制打印机端填写信息，不含密码。",false); }
                catch { Notify("无法访问剪贴板，请重试。",true); }
            });
            ActionButton("复制并打开打印机",298,595,195,39,false,delegate { OpenPrinter(); });
            ActionButton("配置共享…",505,595,165,39,true,delegate { CheckOrApply(true); });
            CancelButton = null;
        }
        Label Caption(string text,int x,int y,int w,int h) {
            var label = new Label { Text=text, TextAlign=ContentAlignment.MiddleLeft, AutoEllipsis=true, UseMnemonic=false };
            label.SetBounds(x,y,w,h); Controls.Add(label); return label;
        }
        TextBox Field(string name,string value,int y,bool shortBox) {
            Caption(name,30,y-1,185,28);
            var box = new TextBox { Text=value,MaxLength=250,AccessibleName=name };
            box.SetBounds(220,y,shortBox ? 326 : 450,28); Controls.Add(box); return box;
        }
        Button ActionButton(string name,int x,int y,int w,int h,bool primary, EventHandler onClick) {
            var b = new Button { Text=name, FlatStyle=FlatStyle.Flat, Cursor=Cursors.Hand,
                ForeColor=primary ? Color.White : Teal, BackColor=primary ? Teal : Color.White };
            b.FlatAppearance.BorderColor = primary ? Teal : Color.FromArgb(155,192,190);
            b.SetBounds(x,y,w,h); b.Click += onClick; Controls.Add(b); return b;
        }
        internal const string PrinterUrl="http://192.168.1.50/";
        internal static ProcessStartInfo PrinterLaunch(string ego) {
            return File.Exists(ego) ? new ProcessStartInfo(ego,PrinterUrl) { UseShellExecute=false }
                : new ProcessStartInfo(PrinterUrl) { UseShellExecute=true };
        }
        void OpenPrinter() {
            bool copied=false;
            try { Clipboard.SetText(PrinterSummary()); copied=true; } catch (System.Runtime.InteropServices.ExternalException) {}
            try {
                string ego=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"Citro Labs\ego lite\Application\ego.exe");
                using (Process p=Process.Start(PrinterLaunch(ego))) {}
                Notify((copied ? "已复制参考信息。":"复制失败，请手动填写。")+"已请求打开 192.168.1.50，请登录管理员并新注册 SMB。\r\n兼容助手 1.2 可在空白「名称」框粘贴四项。请核对主机名选项、输入密码后保存。",!copied);
            } catch (Exception) { Notify("无法启动浏览器，请手动打开 "+PrinterUrl,true); }
        }
        void Browse() {
            using (var d = new FolderBrowserDialog()) {
                d.Description = "选择用于接收扫描文件的专用空文件夹，例如桌面的 scan2";
                d.SelectedPath = Directory.Exists(PathBox.Text) ? PathBox.Text : desktop;
                if (d.ShowDialog(this) == DialogResult.OK) Choose(d.SelectedPath);
            }
        }
        internal void Choose(string path) {
            PathBox.Text = path; ShareBox.Text = Path.GetFileName(path.TrimEnd('\\'));
        }
        internal void ReloadAccounts(Accounts updated,string selected) {
            accounts=updated;
            UserBox.BeginUpdate();
            try {
                UserBox.Items.Clear();
                UserBox.Items.AddRange(accounts.Available);
                UserBox.Text=selected;
            } finally { UserBox.EndUpdate(); }
            RefreshHint();
        }
        async void CreateAccount() {
            try {
                var before = Accounts.Read();
                var suggested = before.Suggest(UserBox.Text.Trim());
                string created = null;
                if (Sharing.IsAdmin) {
                    using (var dialog = new AccountDialog(suggested,Accounts.Create)) {
                        if (dialog.ShowDialog(this)!=DialogResult.OK) return;
                        created = dialog.CreatedName;
                    }
                } else {
                    // The elevated process owns both password controls. Only a
                    // validated account name is passed on the command line.
                    var psi = new ProcessStartInfo(Application.ExecutablePath,"--create-account \""+suggested+"\"") {
                        Verb="runas",UseShellExecute=true,WorkingDirectory=Environment.SystemDirectory
                    };
                    using (var child=Process.Start(psi)) {
                        Enabled=false;
                        try { await System.Threading.Tasks.Task.Run(() => child.WaitForExit()); }
                        finally { Enabled=true; Activate(); }
                        if (child.ExitCode!=0) {
                            Notify(child.ExitCode==1 ? "已取消创建。" : "创建未完成，请展开账号列表核对。",true);
                            return;
                        }
                    }
                }
                var after=Accounts.Read();
                var added=after.Available.Where(name=>!before.Contains(name)).ToArray();
                if (created==null && !before.Incomplete && !after.Incomplete && added.Length==1) created=added[0];
                ReloadAccounts(after,created ?? "");
                Notify(created==null ? "账号已创建。请在下拉框中选择刚创建的账号，再配置共享。" :
                    "已创建并选中「"+created+"」。请继续配置共享，并在打印机端填写刚设置的密码。",false);
            } catch (Win32Exception e) {
                Notify(e.NativeErrorCode==1223 ? "已取消管理员授权，未创建账号。" : e.Message,true);
            } catch (Exception e) { Notify(e.Message,true); }
        }
        internal Request Current() { return new Request(HostBox.Text,UserBox.Text,PathBox.Text,ShareBox.Text); }
        // The address book label belongs only in the printer instructions.
        // Keep it out of the elevated Windows share request.
        internal string PrinterSummary() {
            string name = DisplayNameBox.Text.Trim();
            return "名称           " + (name.Length == 0 ? "（在打印机通讯簿中填写）" : name) +
                "\r\n" + Current().Summary;
        }
        void Notify(string text,bool warning) {
            Status.Text = text; Status.ForeColor = warning ? Color.FromArgb(155,69,19) : Subtle;
        }
        void RefreshHint() {
            var r = Current();
            Hint.Text = PrinterSummary();
            string reason=accounts.Explain(r.User);
            AccountHint.Text=reason.Length==0 ? "已找到本地账号。请确认你知道该账号的密码。" : reason;
            AccountHint.ForeColor=reason.Length==0 ? Teal : Color.FromArgb(155,69,19);
            if (!Sharing.Same(local,r.Host)) Notify("电脑名称与本机不同，请确认它是本机的别名。此工具不配置远程电脑。",true);
            else Notify("请选择专用空文件夹。可先点「仅检查」查看待执行的操作。\r\n打印机需要账号密码，不能使用 Windows Hello PIN。",false);
        }
        internal void CheckOrApply(bool write) {
            var r = Current();
            try {
                UseWaitCursor = true;
                accounts=Accounts.Read();
                RefreshHint();
                if (r.User.Length==0) { UserBox.Focus(); return; }
                if (!accounts.Contains(r.User) && !accounts.Incomplete) { UserBox.Focus(); return; }
                r.Validate();
                if (!write) {
                    var plan = Sharing.Inspect(r);
                    if (plan.Steps.Length > 0) {
                        Notify("待执行    " + String.Join("，",plan.Steps) + "。",false);
                        return;
                    }
                } else if (Sharing.IsAdmin) {
                    if (!Program.Review(r,this)) { Notify("已取消，未执行配置。",false); return; }
                } else {
                    var psi = new ProcessStartInfo(Application.ExecutablePath,r.Arguments()) {
                        Verb="runas", UseShellExecute=true, WorkingDirectory=Environment.SystemDirectory
                    };
                    using (var child = Process.Start(psi)) {
                        child.WaitForExit();
                        if (child.ExitCode != 0) {
                            Notify(child.ExitCode == 1 ? "已取消，未执行配置。" : "未能确认配置成功，请点「仅检查」复核。",true);
                            return;
                        }
                    }
                }
                Notify("本机共享和文件夹权限已就绪。请在打印机上试扫，核对主机名和密码。",false);
            } catch (Win32Exception e) { Notify(e.NativeErrorCode == 1223 ? "已取消管理员授权，未执行配置。" : e.Message,true); }
            catch (Exception e) { Notify("未完成    " + e.Message,true); }
            finally { UseWaitCursor = false; }
        }
    }
}
