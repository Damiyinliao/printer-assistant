using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ScanFolder {
    internal sealed class Accounts {
        internal enum Kind { Local, Disabled, BuiltIn, Connected, Unknown }
        readonly Dictionary<string,Kind> entries = new Dictionary<string,Kind>(StringComparer.OrdinalIgnoreCase);
        internal bool Incomplete;
        internal void Add(string name, Kind kind) { entries[name] = kind; }
        internal bool Contains(string name) { return entries.ContainsKey(name); }
        internal string[] Available {
            get { return entries.Where(e=>e.Value==Kind.Local).Select(e=>e.Key).OrderBy(n=>n).ToArray(); }
        }
        internal string Preferred {
            get { return new[]{"ScanUser"}.FirstOrDefault(n=>Available.Contains(n,StringComparer.OrdinalIgnoreCase)) ?? ""; }
        }
        internal string Explain(string name) {
            Kind kind;
            if (name.Length == 0) {
                if (Available.Length > 0) return "请选择已有本地账号，或点击「新建账号」为扫描单独建一个。";
                return Incomplete ? "未能完整读取本地账号，请手动填写账号后点「仅检查」。"
                    : "未找到可用的本地账号。请点击「新建账号」，或在 Windows 设置中添加。";
            }
            if (!entries.TryGetValue(name,out kind))
                return Incomplete ? "未能完整读取账号列表，请点「仅检查」复核。" : "本机没有这个账号。请核对拼写，或点击「新建账号」。";
            switch (kind) {
                case Kind.Disabled: return "这个账号已禁用或锁定。请选择其他账号或新建账号。";
                case Kind.BuiltIn: return "请选择普通账号，避免使用 Windows 系统内置账号。";
                case Kind.Connected: return "此账号关联了在线身份，建议为扫描新建一个本地账号。";
                case Kind.Unknown: return "无法确认此账号的类型。请核对账号或新建扫描账号。";
                default: return "";
            }
        }
        [DllImport("Netapi32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern uint NetUserGetInfo(string server,string user,uint level,out IntPtr buffer);
        [DllImport("Netapi32.dll",ExactSpelling=true)]
        static extern uint NetApiBufferFree(IntPtr buffer);
        // Level 24 exposes a flag for online identities. Only read that flag.
        static Kind IdentityKind(string name) {
            IntPtr buffer;
            uint result = NetUserGetInfo(null,name,24,out buffer);
            try {
                if (result != 0 || buffer == IntPtr.Zero) return Kind.Unknown;
                return Marshal.ReadInt32(buffer) != 0 ? Kind.Connected : Kind.Local;
            } finally { if (buffer != IntPtr.Zero) NetApiBufferFree(buffer); }
        }
        internal static Accounts Read() {
            var list = new Accounts();
            try {
                using (var search = new ManagementObjectSearcher("SELECT Name,SID,Disabled,Lockout FROM Win32_UserAccount WHERE LocalAccount=True"))
                using (var users = search.Get()) {
                    foreach (ManagementObject u in users) using(u) {
                        string name=(string)u["Name"];
                        Kind kind;
                        if (Regex.IsMatch((string)u["SID"],@"-(500|501|503|504)$")) kind=Kind.BuiltIn;
                        else if (!Object.Equals(u["Disabled"],false) || Object.Equals(u["Lockout"],true)) kind=Kind.Disabled;
                        else kind=IdentityKind(name);
                        list.Add(name,kind);
                        if (kind==Kind.Unknown) list.Incomplete=true;
                    }
                }
            } catch (Exception) { list.Incomplete=true; }
            return list;
        }
        internal string Suggest(string typed) {
            if (ValidName(typed) && !Contains(typed)) return typed;
            string hint = "ScanUser";
            for (int i=2;Contains(hint);i++) hint="ScanUser"+i;
            return hint;
        }
        internal static bool ValidName(string name) {
            return Regex.IsMatch(name,@"\A[\p{L}\d_-][\p{L}\d_. -]{0,19}\z") &&
                !name.EndsWith(".") && !name.EndsWith(" ") && !Sharing.Same(name,Environment.MachineName);
        }
        internal static void Validate(string name,string password,string confirmation) {
            if (!ValidName(name)) throw new Exception("请输入 1～20 字的账号名，可用中文、字母、数字、下划线或短横线，不能与电脑同名。");
            if (String.IsNullOrWhiteSpace(password)) throw new Exception("请设置非空密码，建议使用独立的长密码。");
            if (password.Length>64 || password.IndexOf('"')>=0 || password.IndexOf('\0')>=0)
                throw new Exception("为兼容打印机，密码最多 64 个字符，且不能含英文双引号。");
            if (password!=confirmation) throw new Exception("两次输入的密码不一致，请重新确认。");
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct UserInfo1 {
            public string name;
            public IntPtr password;
            public uint passwordAge, privilege;
            public string home, comment;
            public uint flags;
            public string script;
        }
        [DllImport("Netapi32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern uint NetUserAdd(string server,uint level,ref UserInfo1 info,out uint parameter);
        internal static void CheckResult(uint code) {
            switch (code) {
                case 0: return;
                case 2223: case 2224: case 1379: case 1316:
                    throw new Exception("此名称已被账号或组使用，请更换名称。已有账号和密码未更改。");
                case 2245: case 1325: case 2246: case 2247:
                    throw new Exception("密码不符合 Windows 策略，请增加长度并混合使用大小写字母、数字和符号。");
                case 5: throw new Exception("当前权限或组织策略不允许创建本地账号，请联系管理员。");
                default: throw new Exception("Windows 创建失败（"+code+"）"+new Win32Exception((int)code).Message);
            }
        }
        internal static void Create(string name,string password) {
            if (!Sharing.IsAdmin) throw new Exception("请允许 Windows 管理员授权后再创建账号。");
            Validate(name,password,password);
            if (Read().Contains(name)) CheckResult(2224);
            // Local workstation only, USER_PRIV_USER, UF_SCRIPT | UF_NORMAL_ACCOUNT.
            // Leave Windows password expiration and other local policies intact.
            using (var systems = new ManagementObjectSearcher("SELECT ProductType FROM Win32_OperatingSystem"))
            using (var result = systems.Get()) {
                if (!result.Cast<ManagementObject>().Any(x=>Convert.ToUInt32(x["ProductType"])==1))
                    throw new Exception("只支持在 Windows 客户端电脑上创建本地账号。");
            }
            var info = new UserInfo1 { name=name, privilege=1, flags=0x201, comment="SMB 扫描接收账号" };
            info.password=Marshal.StringToHGlobalUni(password);
            try {
                uint parameter;
                CheckResult(NetUserAdd(null,1,ref info,out parameter));
            } finally { Marshal.ZeroFreeGlobalAllocUnicode(info.password); }
        }
    }

    internal sealed class AccountDialog : Form {
        internal readonly TextBox Login, Password, Confirm;
        internal readonly Button CreateButton;
        internal readonly Label Status;
        internal string CreatedName;
        internal AccountDialog(string suggested, Action<string,string> create) {
            Text="新建扫描账号"; StartPosition=FormStartPosition.CenterScreen;
            FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false; MinimizeBox=false;
            Font=new Font("Microsoft YaHei UI",10); AutoScaleMode=AutoScaleMode.None;
            BackColor=Color.White; ForeColor=Color.FromArgb(19,47,58); ClientSize=new Size(496,387);
            var title=Line("新建本地扫描账号",16,36);
            title.Font=new Font(Font.FontFamily,15,FontStyle.Bold);
            Line("将在 "+Environment.MachineName+" 上创建 Windows 标准用户，不授予管理员权限。",54,40);
            Login=Input("账号名",104,false); Login.Text=suggested;
            Password=Input("设置密码",150,true);
            Confirm=Input("确认密码",196,true);
            Status=Line("请设置独立的长密码，稍后在打印机上填写同一密码。\r\n助手不保存密码。新账号可能出现在 Windows 登录界面。",233,69);
            Status.ForeColor=Color.FromArgb(68,91,103);
            var cancel=new Button {Text="取消",DialogResult=DialogResult.Cancel,FlatStyle=FlatStyle.Flat};
            cancel.SetBounds(212,321,100,39); Controls.Add(cancel); CancelButton=cancel;
            CreateButton=new Button {Text="确认创建",BackColor=Color.FromArgb(0,104,99),
                ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
            CreateButton.SetBounds(324,321,144,39); Controls.Add(CreateButton);
            CreateButton.Click+=delegate {
                CreateButton.Enabled=false;
                try {
                    string name=Login.Text.Trim();
                    Accounts.Validate(name,Password.Text,Confirm.Text);
                    create(name,Password.Text);
                    CreatedName=name; DialogResult=DialogResult.OK;
                } catch(Exception e) {
                    Status.Text=e.Message; Status.ForeColor=Color.FromArgb(155,69,19);
                } finally {
                    Password.Clear(); Confirm.Clear(); CreateButton.Enabled=true;
                }
            };
        }
        Label Line(string text,int top,int height) {
            var l=new Label {Text=text,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false};
            l.SetBounds(28,top,440,height); Controls.Add(l); return l;
        }
        TextBox Input(string caption,int top,bool hidden) {
            Line(caption,top,27).Width=104;
            var b=new TextBox {AccessibleName=caption,UseSystemPasswordChar=hidden,MaxLength=hidden?65:21};
            b.SetBounds(140,top,328,28); Controls.Add(b); return b;
        }
    }
}

