using System;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace ScanFolder {
 internal static class BrowserTest {
    internal static int Run(){
      int result=1;
      using(var main=new ScanWindow(new Accounts()))
      using(var form=new Printer(main)){
        form.Opacity=0; form.ShowInTaskbar=false;
        form.Shown+=async delegate{
          try{
            for(int i=0;i<40&&!form.StatusText.StartsWith("已打开")&&!form.StatusText.Contains("失败");i++)await Task.Delay(500);
            Console.WriteLine(form.StatusText);
            await Task.Delay(1800);
            var web=form.View;
            Console.WriteLine(await web.ExecuteScriptAsync("[document.title,location.pathname,typeof XSLTProcessor,document.contentType,document.body.innerText.length,document.querySelectorAll('a,input').length,document.body.offsetHeight]"));
            using(var ms=new System.IO.MemoryStream()){
              await web.CoreWebView2.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png,ms);
              ms.Position=0;
              using(var bmp=new System.Drawing.Bitmap(ms)){
                int dark=0;
                for(int x=0;x<bmp.Width;x+=8)for(int y=0;y<bmp.Height;y+=8)if(bmp.GetPixel(x,y).GetBrightness()<0.7)dark++;
                Console.WriteLine("Rendered pixels sampled: "+dark);
                if(dark<20)throw new Exception("blank page");
              }
            }
            var script=Printer.FillScript(new[]{"技术2","TEST-PC","scan_test","ScanUser"});
            var test=@"(()=>{const m={};for(const k of ['NAM','HOS','DIR','LOG'])m['AC_A_SMB_'+k]={value:'',maxLength:64,getClientRects:()=>[1]};
              const window={document:{getElementById:k=>m[k]},frames:[]};const run=()=>"+script+@";
              return run()==='ok' && Object.values(m).map(f=>f.value).join('|')==='技术2|TEST-PC|scan_test|ScanUser' && run()==='occupied';})()";
            if(await web.ExecuteScriptAsync(test)!="true")throw new Exception("fill test");
            Console.WriteLine("PASS mock fill + no overwrite");result=0;
          }catch(Exception e){Console.WriteLine(e);}finally{form.Close();}
        };
        Application.Run(form);
      }
      return result;
    }
 }
}
