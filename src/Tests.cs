using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Windows.Forms;
namespace ScanFolder {
    class Tests {
        static void Assert(bool ok,string label) {
            if (!ok) throw new Exception(label);
            Console.WriteLine("PASS  " + label);
        }
        static void Preview(Form form,string file) {
            form.ShowInTaskbar=false; form.Opacity=0; form.Show(); Application.DoEvents();
            using (var image=new Bitmap(form.Width,form.Height)) {
                form.DrawToBitmap(image,new Rectangle(0,0,form.Width,form.Height));
                image.Save(file,System.Drawing.Imaging.ImageFormat.Png);
            }
        }
        static void TestAccounts() {
            var empty=new Accounts();
            empty.Add("DefaultAccount", Accounts.Kind.BuiltIn);
            empty.Add("disabled",Accounts.Kind.Disabled);
            empty.Add("online",Accounts.Kind.Connected);
            using (var ui=new ScanWindow(empty)) {
                Assert(ui.UserBox.Items.Count==0 && ui.AccountHint.Text.Contains("未找到可用"),"no eligible accounts");
                Preview(ui,"no-account.png");
                ui.UserBox.Text="disabled"; Assert(ui.AccountHint.Text.Contains("禁用"),"disabled account");
                ui.UserBox.Text="online"; Assert(ui.AccountHint.Text.Contains("在线身份"),"connected account");
                ui.UserBox.Text="missing"; Assert(ui.AccountHint.Text.Contains("没有这个账号"),"missing name");
                empty.Incomplete=true;
                ui.ReloadAccounts(empty,""); Assert(ui.AccountHint.Text.Contains("未能完整"),"lookup failure distinct from missing");
                var after=new Accounts(); after.Add("ScanUser",Accounts.Kind.Local);
                ui.ReloadAccounts(after,"ScanUser");
                Assert(ui.Current().User=="ScanUser" && ui.UserBox.Items.Count==1 && ui.PrinterSummary().Contains("ScanUser"),"new account selection");
                Assert(after.Suggest("ScanUser")=="ScanUser2","avoid name collisions");
            }
            int calls=0;
            using (var dialog=new AccountDialog("ScanUser",delegate(string name,string pass) { calls++; })) {
                Preview(dialog,"create-account.png");
                Assert(dialog.Password.UseSystemPasswordChar && dialog.Confirm.UseSystemPasswordChar,"masked inputs");
                dialog.CreateButton.PerformClick();
                Assert(calls==0,"reject empty password");
                dialog.Password.Text="Test"; dialog.Confirm.Text="Different";
                dialog.CreateButton.PerformClick();
                Assert(calls==0 && dialog.Password.Text=="" && dialog.Confirm.Text=="","reject mismatch and clear");
                string sample=Guid.NewGuid().ToString();
                dialog.Password.Text=dialog.Confirm.Text=sample;
                dialog.CreateButton.PerformClick();
                Assert(calls==1 && dialog.CreatedName=="ScanUser" && dialog.Password.Text=="","creation dialog, simulated success");
            }
            Assert(!Accounts.ValidName("domain\\name") && !Accounts.ValidName("..") && !Accounts.ValidName("bad\"name"),"unsafe names rejected");
            foreach (uint code in new uint[]{2224,2245,5}) {
                bool rejected=false;
                try { Accounts.CheckResult(code); } catch(Exception) { rejected=true; }
                Assert(rejected,"Windows create failure "+code);
            }
        }
        [STAThread]
        public static int Main(string[] flags) {
            try {
                Application.EnableVisualStyles();
                Bundle.Init(); if(flags.Length==1 && flags[0]=="--browser")return BrowserTest.Run();
                Assert(Bundle.Address("192.168.1.50")=="http://192.168.1.50/","printer address");
                Assert(Bundle.Address("192.168.1.50@example.com")==null && Bundle.Address("127.0.0.1")==null && Bundle.Address("8.8.8.8")==null,"restrict addresses");
                TestAccounts();
                using (var ui = new ScanWindow()) {
                    ui.Opacity=0; ui.ShowInTaskbar=false; ui.Show(); Application.DoEvents();
                    if (ui.UserBox.Text=="" && ui.UserBox.Items.Count>0) ui.UserBox.SelectedIndex=0;
                    var req = ui.Current();
                    Console.WriteLine("Local choices: " + ui.UserBox.Items.Count + ", " + ui.AccountHint.Text);
                    Assert(req.Host == Dns.GetHostName(),"hostname");
                    ui.HostBox.Text="other"; ui.ResetHost.PerformClick();
                    Assert(ui.Current().Host==req.Host,"reset hostname");
                    Assert(ui.DisplayNameBox.MaxLength==24 && ui.DisplayNameBox.Text=="","optional 24-character display name");
                    ui.DisplayNameBox.Text="技术2";
                    Assert(ui.PrinterSummary().StartsWith("名称") && ui.PrinterSummary().Contains("技术2\r\n") &&
                        ui.PrinterSummary()==ui.Hint.Text && ui.PrinterSummary().Contains("文件路径    scan2\r\n"),
                        "copied name and file path match preview");
                    Assert(req.Arguments()==ui.Current().Arguments(),"display name is excluded from SMB configuration");
                    ui.ShareBox.Text="example";
                    Assert(ui.DisplayNameBox.Text=="技术2" && ui.Hint.Text.Contains("文件路径    example\r\n") &&
                        ui.Current().NetworkPath.EndsWith(@"\example"),"independent share name");
                    ui.Choose(Path.Combine(Path.GetDirectoryName(req.Folder),"扫描 测试"));
                    Assert(ui.Current().Share=="扫描 测试" && ui.Hint.Text.Contains("扫描 测试") &&
                        ui.DisplayNameBox.Text=="技术2","folder selection preserves display name");
                    ui.Choose(req.Folder);
                    using (var bitmap = new Bitmap(ui.Width,ui.Height)) {
                        ui.DrawToBitmap(bitmap,new Rectangle(0,0,ui.Width,ui.Height));
                        bitmap.Save("preview.png",System.Drawing.Imaging.ImageFormat.Png);
                    }
                    if (req.User.Length==0) { Console.WriteLine("SKIP local account inspection"); return 0; }
                    req.Validate();
                    var plan = Sharing.Inspect(req);
                    Assert(plan.Sid!=null,"read-only inspection");
                    ui.CheckButton.PerformClick();
                    Console.WriteLine(ui.Status.Text);
                    using (var c=Sharing.SmbClass())
                    using (var args=Sharing.Parameters(c,req)) {
                        Assert((string)args["Path"]==req.Folder && ((string[])args["ChangeAccess"])[0]==req.Account,"SMB provider parameters only");
                    }
                    var acl = new DirectorySecurity();
                    acl.AddAccessRule(Sharing.Rule(plan.Sid));
                    Assert(Sharing.HasModify(acl,plan.Sid),"directory ACL model");
                    var ace="(A;;0x1301bf;;;"+plan.Sid.Value+")";
                    Assert(Sharing.DedicatedShare("D:"+ace,plan.Sid) &&
                        !Sharing.DedicatedShare("D:"+ace+"(A;;0x1200a9;;;WD)",plan.Sid),"exclusive SMB access check");
                    foreach (string path in new[]{@"C:\",@"C:\Users\..\Windows",@"\\server\folder","D:\\test\"bad"}) {
                        bool refused = false;
                        try { new Request(req.Host,req.User,path,"scan2").Arguments(); } catch { refused=true; }
                        Assert(refused,"invalid path rejected");
                    }
                }
                return 0;
            } catch(Exception e) { Console.WriteLine(e); return 1; }
        }
    }
}
