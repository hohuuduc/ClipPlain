using System;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Runtime.InteropServices;

sealed class ClipPlain : Form {
    [DllImport("user32")] static extern bool AddClipboardFormatListener(IntPtr h);
    [DllImport("user32")] static extern bool RemoveClipboardFormatListener(IntPtr h);
    [DllImport("user32")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32")] static extern bool OpenClipboard(IntPtr h);
    [DllImport("user32")] static extern bool CloseClipboard();
    [DllImport("user32")] static extern bool EmptyClipboard();
    [DllImport("user32")] static extern bool IsClipboardFormatAvailable(uint f);
    [DllImport("user32")] static extern IntPtr GetClipboardData(uint f);
    [DllImport("user32")] static extern IntPtr SetClipboardData(uint f, IntPtr p);
    [DllImport("user32", CharSet=CharSet.Unicode)] static extern uint RegisterClipboardFormat(string name);
    [DllImport("kernel32")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr size);
    [DllImport("kernel32")] static extern IntPtr GlobalFree(IntPtr h);
    [DllImport("kernel32")] static extern IntPtr GlobalLock(IntPtr h);
    [DllImport("kernel32")] static extern bool GlobalUnlock(IntPtr h);
    [DllImport("kernel32")] static extern UIntPtr GlobalSize(IntPtr h);
    [DllImport("user32")] static extern bool DestroyIcon(IntPtr h);

    const uint UnicodeText=13;
    static readonly uint html=RegisterClipboardFormat("HTML Format"), rtf=RegisterClipboardFormat("Rich Text Format");
    static readonly uint[] excluded={15,RegisterClipboardFormat("FileGroupDescriptorW"),
        RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing"),
        RegisterClipboardFormat("CanIncludeInClipboardHistory"),RegisterClipboardFormat("CanUploadToCloudClipboard")};
    readonly NotifyIcon tray=new NotifyIcon();
    readonly ToolStripMenuItem toggle=new ToolStripMenuItem();
    readonly System.Windows.Forms.Timer retry=new System.Windows.Forms.Timer { Interval=35 };
    readonly Icon on=Badge(true), off=Badge(false);
    bool active;
    int attempts;
    uint pending;

    static Icon Badge(bool enabled) {
        using(var b=new Bitmap(32,32))
        using(var g=Graphics.FromImage(b))
        using(var fill=new SolidBrush(enabled?Color.FromArgb(0,133,104):Color.SlateGray)) {
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.FillEllipse(fill,1,1,30,30);
            g.DrawEllipse(Pens.White,1,1,30,30);
            if(enabled) { g.FillRectangle(Brushes.White,8,8,16,4); g.FillRectangle(Brushes.White,14,10,4,14); }
            else { g.FillRectangle(Brushes.White,10,9,4,14); g.FillRectangle(Brushes.White,18,9,4,14); }
            IntPtr h=b.GetHicon();
            try { return (Icon)Icon.FromHandle(h).Clone(); } finally { DestroyIcon(h); }
        }
    }
    ClipPlain() {
        ShowInTaskbar=false;
        var menu=new ContextMenuStrip();
        menu.Items.Add(toggle);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Thoát",null,delegate { Application.ExitThread(); });
        tray.ContextMenuStrip=menu;
        toggle.Click+=delegate { Switch(); };
        tray.MouseClick+=delegate(object sender,MouseEventArgs e){ if(e.Button==MouseButtons.Left) Switch(); };
        retry.Tick+=delegate { ProcessCopy(); };
        Switch();
        tray.Visible=true;
    }
    void Switch() {
        retry.Stop();
        if(active) RemoveClipboardFormatListener(Handle);
        else if(!AddClipboardFormatListener(Handle)) {
            MessageBox.Show("Không thể theo dõi clipboard.","ClipPlain");
            return;
        }
        active=!active;
        tray.Icon=active?on:off;
        tray.Text=active?"ClipPlain • Đang bỏ định dạng":"ClipPlain • Đã tắt";
        toggle.Text=active?"Tắt bỏ định dạng":"Bật bỏ định dạng";
    }
    protected override void WndProc(ref Message m) {
        if(m.Msg==0x31D && active) {
            pending=GetClipboardSequenceNumber();
            attempts=0;
            ProcessCopy();
        }
        base.WndProc(ref m);
    }
    void ProcessCopy() {
        retry.Stop();
        if(!active) return;
        if(!OpenClipboard(Handle)) { if(++attempts<15) retry.Start(); return; }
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
                else tray.ShowBalloonTip(3000,"ClipPlain","Không ghi được clipboard. Hãy sao chép lại.",ToolTipIcon.Warning);
            }
        } finally {
            CloseClipboard();
            if(copy!=IntPtr.Zero) GlobalFree(copy);
        }
    }
    protected override void Dispose(bool disposing) {
        if(disposing && !IsDisposed) {
            if(active && IsHandleCreated) RemoveClipboardFormatListener(Handle);
            active=false;
            retry.Dispose();
            tray.Visible=false;
            tray.ContextMenuStrip.Dispose();
            tray.Dispose();
            on.Dispose(); off.Dispose();
        }
        base.Dispose(disposing);
    }
    [STAThread] static void Main() {
        bool first;
        using(var mutex=new Mutex(true,@"Local\ClipPlain_1",out first)) {
            if(!first) { MessageBox.Show("ClipPlain đang chạy trong khay hệ thống.","ClipPlain"); return; }
            Application.EnableVisualStyles();
            using(var app=new ClipPlain()) Application.Run();
        }
    }
}
