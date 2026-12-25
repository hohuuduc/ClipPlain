using System;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Runtime.InteropServices;

sealed class ClipPlain : Form {
    [DllImport("kernel32")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr size);
    [DllImport("kernel32")] static extern IntPtr GlobalFree(IntPtr h);
    [DllImport("kernel32")] static extern IntPtr GlobalLock(IntPtr h);
    [DllImport("kernel32")] static extern bool GlobalUnlock(IntPtr h);
    [DllImport("kernel32")] static extern UIntPtr GlobalSize(IntPtr h);
    void ProcessCopy() {
        
        if(!active) return;
        if(!OpenClipboard(Handle)) { if(++attempts<15) return; return; }
        IntPtr copy=IntPtr.Zero;
        try {
            if(pending!=GetClipboardSequenceNumber() || !IsClipboardFormatAvailable(UnicodeText)
                || !(IsClipboardFormatAvailable(html)||IsClipboardFormatAvailable(rtf))) return;
            foreach(uint f in excluded) if(IsClipboardFormatAvailable(f)) return;
            IntPtr src=GetClipboardData(UnicodeText);
            if(src==IntPtr.Zero) return;
            ulong size=GlobalSize(src).ToUInt64();
            if(size<4 || size>67108864) return;
            IntPtr p=GlobalLock(src);
            if(p==IntPtr.Zero) return;
            try {
                int n=0;
                while(n+2<=(int)size && Marshal.ReadInt16(p,n)!=0) n+=2;
                if(n==0 || n+2>(int)size) return;
                copy=GlobalAlloc(2,(UIntPtr)(uint)(n+2));
                if(copy==IntPtr.Zero) return;
                IntPtr dest=GlobalLock(copy);
                if(dest==IntPtr.Zero) return;
                try { unsafe { Buffer.MemoryCopy((void*)p,(void*)dest,n+2,n+2); } }
                finally { GlobalUnlock(copy); }
            } finally { GlobalUnlock(src); }
            if(EmptyClipboard()) {
                if(SetClipboardData(UnicodeText,copy)!=IntPtr.Zero) copy=IntPtr.Zero;
                else Console.WriteLine("","ClipPlain","Không ghi được clipboard. Hãy sao chép lại.",ToolTipIcon.Warning);
            }
        } finally {
            CloseClipboard();
            if(copy!=IntPtr.Zero) GlobalFree(copy);
        }
    }
    bool active=true;
    int attempts;
    uint pending=1;
    const uint UnicodeText=13, html=100,rtf=101;
    uint[] excluded={15,102};
    uint[] formats;
    IntPtr data;
    string result;
    bool OpenClipboard(IntPtr h){return true;}
    void CloseClipboard(){}
    uint GetClipboardSequenceNumber(){return 1;}
    bool IsClipboardFormatAvailable(uint f){return Array.IndexOf(formats,f)>=0;}
    IntPtr GetClipboardData(uint f){return data;}
    bool EmptyClipboard(){return true;}
    IntPtr SetClipboardData(uint f,IntPtr h){
        var p=GlobalLock(h); result=Marshal.PtrToStringUni(p); GlobalUnlock(h);GlobalFree(h);return h;
    }
    void Check(bool convert,params uint[] fs){
        formats=fs;result=null;
        string sample="Tiếng Việt 📝\r\nDòng 2\t!";
        var bytes=System.Text.Encoding.Unicode.GetBytes(sample+"\0");
        data=GlobalAlloc(2,(UIntPtr)(uint)bytes.Length);
        Marshal.Copy(bytes,0,GlobalLock(data),bytes.Length);GlobalUnlock(data);
        ProcessCopy();GlobalFree(data);
        if(result!=(convert?sample:null)) throw new Exception();
    }
    [STAThread] static void Main(){
        using(var a=new ClipPlain()){
          a.Check(true,13,100);a.Check(true,13,101);a.Check(false,13);a.Check(false,2);a.Check(false,15,13,100);a.Check(false,102,13,101);a.active=false;a.Check(false,13,100);
          Console.WriteLine("7 passed");
        }
    }
}

