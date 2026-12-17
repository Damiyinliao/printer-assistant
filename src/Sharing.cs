using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;

namespace ScanFolder {
    internal sealed class Request {
        internal string Host, User, Folder, Share;
        internal Request(string host, string user, string path, string share) {
            Host = host.Trim(); User = user.Trim(); Folder = path.Trim().TrimEnd('\\'); Share = share.Trim();
        }
        internal string NetworkPath { get { return @"\\" + Host + "\\" + Share; } }
        internal string Account { get { return Environment.MachineName + "\\" + User; } }
        internal string Summary {
            get { return "主机地址    " + Host + "    （勾选「输入主机名称」）\r\n文件路径    " + Share
                + "\r\n用户 ID      " + User + "\r\n共享路径    " + NetworkPath; }
        }
        internal string Arguments() {
            Validate();
            return "--review " + String.Join(" ", new[]{Host, User, Folder, Share}.Select(x => "\"" + x + "\""));
        }
        internal void Validate() {
            if (!Regex.IsMatch(Host, @"\A[\p{L}\d_][\p{L}\d_.-]{0,252}\z") || IPAddressIsLiteral(Host))
                throw new Exception("请输入电脑名称，可点「用本机名」恢复。");
            if (User.Length == 0 || Regex.IsMatch(User, @"[\\/:*?""<>|\[\]\x00-\x1f]"))
                throw new Exception("请填写本机已启用的普通账户名，不带电脑名前缀。");
            if (!Regex.IsMatch(Share, @"\A[\p{L}\d_-][\p{L}\d_. -]{0,79}\z") || Share.EndsWith(".") ||
                Regex.IsMatch(Share, @"^(IPC|ADMIN|PRINT|NETLOGON|SYSVOL)$",RegexOptions.IgnoreCase))
                throw new Exception("请使用简短的共享名称，例如 scan2，不能包含路径。");
            if (!Regex.IsMatch(Folder, @"\A[A-Za-z]:\\[^\\]") ||
                Regex.IsMatch(Folder.Substring(3), @"[:*?""<>|/\x00-\x1f]|[. ](\\|$)") ||
                !Sharing.Same(Path.GetFullPath(Folder), Folder))
                throw new Exception("请选择本地专用文件夹，不能使用根目录、网络路径或相对路径。");
        }
        static bool IPAddressIsLiteral(string input) {
            IPAddress ip; return input.Contains(".") && IPAddress.TryParse(input, out ip);
        }
    }

    internal sealed class Plan {
        internal SecurityIdentifier Sid;
        internal bool DirectoryMissing, PermissionMissing, ShareMissing;
        internal string[] Steps {
            get {
                var list = new List<string>();
                if (DirectoryMissing) list.Add("创建接收文件夹");
                if (PermissionMissing) list.Add("授予扫描账号文件夹修改权限");
                if (ShareMissing) list.Add("仅向该账号授予 SMB 共享更改权限");
                return list.ToArray();
            }
        }
    }

    internal static class Sharing {
        const string Provider = @"\\.\root\Microsoft\Windows\SMB";
        const InheritanceFlags Both = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        internal static bool Same(string a, string b) { return String.Equals(a,b,StringComparison.OrdinalIgnoreCase); }
        internal static bool IsAdmin {
            get { using (var id = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator); }
        }
        internal static SecurityIdentifier LocalSid(string user) {
            using (var search = new ManagementObjectSearcher("SELECT Name, SID, Disabled, Lockout FROM Win32_UserAccount WHERE LocalAccount=True"))
            using (var accounts = search.Get()) {
                foreach (ManagementObject account in accounts) using (account) {
                    if (!Same((string)account["Name"], user) || !Object.Equals(account["Disabled"], false)
                        || Object.Equals(account["Lockout"],true)) continue;
                    var sid = new SecurityIdentifier((string)account["SID"]);
                    if (!Regex.IsMatch(sid.Value, @"-(500|501|503|504)$")) return sid;
                }
            }
            return null;
        }
        internal static bool DedicatedShare(string sddl, SecurityIdentifier sid) {
            if (String.IsNullOrWhiteSpace(sddl)) return false;
            var acl = new RawSecurityDescriptor(sddl).DiscretionaryAcl;
            if (acl == null || acl.Count != 1) return false;
            var entry = acl[0] as CommonAce;
            return entry != null && entry.AceType == AceType.AccessAllowed &&
                sid.Equals(entry.SecurityIdentifier) && (entry.AccessMask & 0x1301bf) == 0x1301bf;
        }
        internal static bool HasModify(DirectorySecurity acl, SecurityIdentifier sid) {
            bool found = false;
            foreach (FileSystemAccessRule rule in acl.GetAccessRules(true,true,typeof(SecurityIdentifier))) {
                if (!sid.Equals(rule.IdentityReference)) continue;
                if (rule.AccessControlType == AccessControlType.Deny) throw new Exception("此账号有拒绝规则，请先检查文件夹安全设置。");
                if ((rule.FileSystemRights & FileSystemRights.Modify) == FileSystemRights.Modify &&
                    (rule.InheritanceFlags & Both) == Both && rule.PropagationFlags == PropagationFlags.None) found = true;
            }
            return found;
        }
        static void CheckPath(DirectoryInfo dir) {
            if (dir.Parent == null || !dir.Parent.Exists || File.Exists(dir.FullName))
                throw new Exception("请选一个专用目录，上级文件夹必须存在，且不能与文件同名。");
            var drive = new DriveInfo(dir.Root.FullName);
            if (drive.DriveType != DriveType.Fixed || drive.DriveFormat != "NTFS")
                throw new Exception("请使用本地 NTFS 固定磁盘。");
            for (var p = dir.Exists ? dir : dir.Parent; p != null; p = p.Parent)
                if ((p.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new Exception("路径包含链接或重解析点，请改用普通本地文件夹。");
        }
        internal static Plan Inspect(Request req) {
            req.Validate();
            var result = new Plan { Sid = LocalSid(req.User), ShareMissing = true };
            if (result.Sid == null) throw new Exception("找不到已启用的本地普通账号，请核对用户名。");
            var dir = new DirectoryInfo(req.Folder);
            CheckPath(dir);
            result.DirectoryMissing = !dir.Exists;
            using (var search = new ManagementObjectSearcher(Provider, "SELECT Name,Path,SecurityDescriptor FROM MSFT_SMBShare"))
            using (var shares = search.Get()) {
                foreach (ManagementObject share in shares) using (share) {
                    string path = (string)share["Path"];
                    if (!Same((string)share["Name"],req.Share)) {
                        if (Same(path,req.Folder)) throw new Exception("该目录已经使用其他名称共享，请另选专用空文件夹。");
                        continue;
                    }
                    if (result.DirectoryMissing || !Same(path,req.Folder) || !result.ShareMissing)
                        throw new Exception("共享名已被占用，请换个名称。不会覆盖原共享。");
                    if (!DedicatedShare((string)share["SecurityDescriptor"],result.Sid))
                        throw new Exception("现有共享包含其他权限，已保留原设置。请选择新的空文件夹和共享名。");
                    result.ShareMissing = false;
                }
            }
            result.PermissionMissing = !dir.Exists || !HasModify(dir.GetAccessControl(AccessControlSections.Access), result.Sid);
            if (dir.Exists && (result.PermissionMissing || result.ShareMissing) && dir.EnumerateFileSystemInfos().Any())
                throw new Exception("新增共享或权限只接受空文件夹，避免意外共享已有文件。");
            return result;
        }
        internal static ManagementBaseObject Parameters(ManagementClass provider, Request req) {
            var input = provider.GetMethodParameters("CreateShare");
            input["Name"] = req.Share;
            input["Path"] = req.Folder;
            input["ChangeAccess"] = new string[]{req.Account};
            return input;
        }
        internal static ManagementClass SmbClass() { return new ManagementClass(Provider + ":MSFT_SMBShare"); }
        static void CreateShare(Request req) {
            using (var provider = SmbClass())
            using (var args = Parameters(provider,req))
            using (var output = provider.InvokeMethod("CreateShare",args,null)) {
                if (output == null || output["ReturnValue"] == null) throw new Exception("Windows 未返回共享结果。");
                uint status = Convert.ToUInt32(output["ReturnValue"]);
                if (status != 0) throw new Exception("Windows 未能创建共享，错误码 " + status);
            }
        }
        internal static FileSystemAccessRule Rule(SecurityIdentifier sid) {
            return new FileSystemAccessRule(sid,FileSystemRights.Modify,Both,PropagationFlags.None,AccessControlType.Allow);
        }
        internal static void Apply(Request req, Plan approved) {
            if (!IsAdmin) throw new Exception("配置需要管理员权限。");
            var plan = Inspect(req);
            if (!approved.Sid.Equals(plan.Sid) || !approved.Steps.SequenceEqual(plan.Steps))
                throw new Exception("配置条件已变化，请重新检查。");
            var dir = new DirectoryInfo(req.Folder);
            if (plan.DirectoryMissing) dir.Create();
            dir.Refresh();
            CheckPath(dir);
            if (dir.EnumerateFileSystemInfos().Any()) throw new Exception("文件夹中已有内容，已停止配置。");
            DirectorySecurity restore = null;
            try {
                if (plan.PermissionMissing) {
                    var acl = dir.GetAccessControl(AccessControlSections.Access);
                    var original = acl.GetSecurityDescriptorBinaryForm();
                    acl.AddAccessRule(Rule(plan.Sid));
                    dir.SetAccessControl(acl);
                    restore = new DirectorySecurity();
                    restore.SetSecurityDescriptorBinaryForm(original,AccessControlSections.Access);
                }
                if (plan.ShareMissing) CreateShare(req);
            } catch (Exception error) {
                if (restore != null) {
                    try { dir.SetAccessControl(restore); }
                    catch { throw new Exception("创建共享失败且权限未能还原，请手动检查目录权限。" + error.Message); }
                }
                throw;
            }
            if (Inspect(req).Steps.Length != 0) throw new Exception("共享复查未通过，请核对 Windows 权限。");
        }
    }
}
