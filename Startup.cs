using System;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed partial class Navigator
{
    const string LoginKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string LoginName="CodexNavigator";
    static string LoginCommand {get{return "\"" + Application.ExecutablePath + "\" --standby";}}
    bool waitingForHost;
    protected override void SetVisibleCore(bool value){base.SetVisibleCore(value && !waitingForHost);}
    static bool LaunchEnabled(RegistryKey key){
        return key!=null && String.Equals(key.GetValue(LoginName) as string,LoginCommand,StringComparison.OrdinalIgnoreCase);
    }
    static void SetLaunchEnabled(RegistryKey key,bool enabled){
        if(enabled)key.SetValue(LoginName,LoginCommand,RegistryValueKind.String);
        else if(LaunchEnabled(key))key.DeleteValue(LoginName,false);
    }
    void AddStartupOption(){
        var item=new ToolStripMenuItem("随 Codex 自动显示（登录后待命）");
        tray.ContextMenuStrip.Items.Add(item);
        tray.ContextMenuStrip.Opening+=delegate{
            try{using(var key=Registry.CurrentUser.OpenSubKey(LoginKey))item.Checked=LaunchEnabled(key);}
            catch(System.Security.SecurityException){item.Enabled=false;}
        };
        item.Click+=delegate{
            try{
                using(var key=Registry.CurrentUser.CreateSubKey(LoginKey)){
                    bool enable=!LaunchEnabled(key);SetLaunchEnabled(key,enable);item.Checked=LaunchEnabled(key);
                }
                string message=item.Checked?"已开启。下次登录 Windows 后将在后台待命，打开 Codex 时显示。":"已关闭登录待命。";
                status.Text=message;tray.ShowBalloonTip(2800,"指令导航",message,ToolTipIcon.Info);
            }catch(Exception ex){MessageBox.Show(this,ex.Message,"无法修改自动启动设置",MessageBoxButtons.OK,MessageBoxIcon.Information);}
        };
        tray.ContextMenuStrip.Items.Add(new ToolStripSeparator());
    }
}
