using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

internal static class WindowsMemory {
    [StructLayout(LayoutKind.Sequential)]
    internal struct Status {
        public uint Length, Load;
        public ulong Total, Available, CommitLimit, CommitAvailable, Virtual, VirtualAvailable, Extended;
    }
    [DllImport("kernel32", SetLastError=true)] static extern bool GlobalMemoryStatusEx(ref Status status);
    [DllImport("kernel32", SetLastError=true)] static extern IntPtr OpenProcess(uint access,bool inherit,int pid);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("psapi",SetLastError=true)] static extern bool EmptyWorkingSet(IntPtr handle);
    [DllImport("kernel32")] static extern IntPtr GetCurrentProcess();
    [DllImport("advapi32",SetLastError=true)] static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
    [StructLayout(LayoutKind.Sequential)] struct Privilege {public uint Count, Low; public int High; public uint Attributes;}
    [DllImport("advapi32",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool LookupPrivilegeValue(string host,string name,out long luid);
    [DllImport("advapi32",SetLastError=true)] static extern bool AdjustTokenPrivileges(IntPtr token,bool disable,ref Privilege set,int length,out Privilege previous,out int required);
    [DllImport("kernel32",SetLastError=true)] static extern bool SetSystemFileCacheSize(IntPtr min,IntPtr max,uint flags);
    [DllImport("user32")] static extern IntPtr GetShellWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr window,out int pid);
    internal static Status Read() {
        var s=new Status(); s.Length=(uint)Marshal.SizeOf(s);
        if(!GlobalMemoryStatusEx(ref s)) throw new Win32Exception();
        return s;
    }
    internal static string Trim() {
        int ok=0, skipped=0;
        foreach(var p in Process.GetProcesses()) using(p) {
            var h=OpenProcess(0x1100,false,p.Id);
            try { if(h!=IntPtr.Zero && EmptyWorkingSet(h)) ok++; else skipped++; }
            finally { if(h!=IntPtr.Zero) CloseHandle(h); }
        }
        return String.Format("Working set dirapikan pada {0} proses / {1} dilewati.",ok,skipped);
    }
    internal static string Cache() {
        IntPtr token;
        if(!OpenProcessToken(GetCurrentProcess(),40,out token)) throw new Win32Exception();
        try {
            long id;
            if(!LookupPrivilegeValue(null,"SeIncreaseQuotaPrivilege",out id)) throw new Win32Exception();
            var set=new Privilege { Count=1, Low=(uint)id, High=(int)(id>>32), Attributes=2 };
            Privilege old,unused; int length;
            if(!AdjustTokenPrivileges(token,false,ref set,Marshal.SizeOf(set),out old,out length) || Marshal.GetLastWin32Error()!=0)
                throw new InvalidOperationException("Untuk membersihkan cache, buka aplikasi lewat Run as administrator.");
            try { if(!SetSystemFileCacheSize(new IntPtr(-1),new IntPtr(-1),0)) throw new Win32Exception(); }
            finally { AdjustTokenPrivileges(token,false,ref old,Marshal.SizeOf(set),out unused,out length); }
        } finally { CloseHandle(token); }
        return "Cache file sistem dibersihkan.";
    }
    internal static string RestartShell() {
        int pid; GetWindowThreadProcessId(GetShellWindow(),out pid);
        if(pid==0) throw new InvalidOperationException("Shell Explorer tidak ditemukan.");
        using(var shell=Process.GetProcessById(pid)) {
            if(!String.Equals(shell.ProcessName,"explorer",StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Shell aktif bukan Explorer.");
            shell.Kill();
            if(!shell.WaitForExit(5000)) throw new InvalidOperationException("Explorer masih berjalan.");
        }
        System.Threading.Thread.Sleep(1000);
        if(GetShellWindow()==IntPtr.Zero) Process.Start(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"));
        return "Restart Windows Explorer diminta.";
    }
}

internal sealed class Cleaner : Window {
    const string OptionsKey=@"Software\TofuCheers\MemoryCleaner", RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static Brush Ink(string hex) { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
    readonly Brush muted=Ink("#ABB8C9"), mint=Ink("#72E5BE"), card=Ink("#1C2632");
    readonly StackPanel page=new StackPanel(), nav=new StackPanel {Orientation=Orientation.Horizontal};
    readonly TextBlock status=new TextBlock {Text="Siap",TextWrapping=TextWrapping.Wrap};
    readonly DispatcherTimer timer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(2)};
    readonly Forms.NotifyIcon tray=new Forms.NotifyIcon();
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly bool[] options=new bool[6];
    readonly string[] tabs={"Memory","Processes","Options","About"};
    readonly Queue<double> history=new Queue<double>();
    TextBlock percentage,usage,stats;
    Polyline line;
    ListView list;
    int current; long count; double sum,min=Double.MaxValue,max;
    TimeSpan nextTrim,nextCache,nextList;
    bool busy,exit;
    public Cleaner(bool test) {
        Title="Tofu Memory Cleaner"; Width=785; Height=610; MinWidth=610; MinHeight=460;
        WindowStartupLocation=WindowStartupLocation.CenterScreen; Background=Ink("#101720"); Foreground=Ink("#F2F6FA"); FontFamily=new FontFamily("Segoe UI");
        try { using(var key=Registry.CurrentUser.OpenSubKey(OptionsKey))
            for(int i=1;i<6;i++) options[i]=key!=null && Convert.ToInt32(key.GetValue("Option"+i,0))==1;
        using(var key=Registry.CurrentUser.OpenSubKey(RunKey)) options[0]=key!=null && key.GetValue("TofuMemoryCleaner")!=null; } catch(System.Security.SecurityException){status.Text="Akses pengaturan dibatasi. Menggunakan pengaturan awal.";}
        var root=new DockPanel {Margin=new Thickness(24,17,24,14)}; Content=root;
        var head=new StackPanel(); DockPanel.SetDock(head,Dock.Top); root.Children.Add(head);
        head.Children.Add(Label("TOFUCHEERS",12,mint)); head.Children.Add(Label("Memory Cleaner",34,Foreground)); head.Children.Add(nav);
        status.Foreground=muted; status.Margin=new Thickness(0,12,0,0); DockPanel.SetDock(status,Dock.Bottom); root.Children.Add(status);
        root.Children.Add(new ScrollViewer {Content=page,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        Open(0); nextTrim=nextCache=TimeSpan.FromMinutes(5); Sample(false);
        if(test) return;
        tray.Icon=System.Drawing.SystemIcons.Application; tray.Text=Title;
        var menu=new Forms.ContextMenuStrip(); menu.Items.Add("Buka",null,(s,e)=>Restore()); menu.Items.Add("Keluar",null,(s,e)=>{exit=true;Close();}); tray.ContextMenuStrip=menu; tray.DoubleClick+=(s,e)=>Restore();
        Closing+=(s,e)=>{if(!exit && !options[1] && !Environment.HasShutdownStarted){e.Cancel=true; Hide();tray.Visible=true;}};
        Closed+=(s,e)=>{timer.Stop();tray.Dispose();menu.Dispose();};
        timer.Tick+=(s,e)=>{try{Sample(true);}catch(Exception err){status.Text=err.Message;}}; timer.Start();
    }
    internal void EndSession(){exit=true;}
    void Restore(){ Show();WindowState=WindowState.Normal;Activate();tray.Visible=false; }
    TextBlock Label(string value,double size,Brush color){return new TextBlock {Text=value,FontSize=size,Foreground=color,TextWrapping=TextWrapping.Wrap};}
    Button ButtonFor(string title,Action action,bool selected=false) {
        var b=new Button {Content=title,Background=selected?mint:card,Foreground=selected?Ink("#10231D"):Foreground,BorderThickness=new Thickness(0),Padding=new Thickness(14,9,14,9),Margin=new Thickness(0,4,8,4),Cursor=System.Windows.Input.Cursors.Hand};
        b.Click+=(s,e)=>action();return b;
    }
    void Open(int index) {
        current=index;page.Children.Clear();nav.Children.Clear();
        for(int i=0;i<tabs.Length;i++){int n=i;nav.Children.Add(ButtonFor(tabs[i],()=>Open(n),i==index));}
        nav.Margin=new Thickness(0,10,0,15);
        if(index==0){
            var panel=new StackPanel();page.Children.Add(new Border{Background=card,CornerRadius=new CornerRadius(12),Padding=new Thickness(20,14,20,14),Child=panel});
            panel.Children.Add(Label("Penggunaan RAM",15,muted));panel.Children.Add(percentage=Label("",42,mint));panel.Children.Add(usage=Label("",15,Foreground));
            line=new Polyline {Stroke=mint,StrokeThickness=1.8};var canvas=new Canvas {Height=62,Width=600,ClipToBounds=true}; canvas.Children.Add(line);
            panel.Children.Add(new Viewbox{Child=canvas,Height=48,Stretch=Stretch.Fill,Margin=new Thickness(0,6,0,6)});
            panel.Children.Add(stats=Label("",13,muted)); Render();
            var actions=new WrapPanel{Margin=new Thickness(0,12,0,0)};page.Children.Add(actions);
            actions.Children.Add(ButtonFor("Trim working set",()=>Run(WindowsMemory.Trim)));
            actions.Children.Add(ButtonFor("Bersihkan cache sistem",()=>Run(WindowsMemory.Cache)));
            actions.Children.Add(ButtonFor("Kosongkan clipboard",()=>{if(Confirm("Hapus isi clipboard saat ini?"))try{Clipboard.Clear();status.Text="Clipboard dikosongkan.";}catch(Exception e){status.Text=e.Message;}}));
            actions.Children.Add(ButtonFor("Restart Explorer",()=>{if(Confirm("Taskbar dan jendela Explorer akan ditutup. Lanjutkan?"))Run(WindowsMemory.RestartShell);}));
        } else if(index==1){
            page.Children.Add(Label("Proses dengan pemakaian RAM tertinggi",19,Foreground));
            list=new ListView{Background=card,Foreground=Foreground,BorderThickness=new Thickness(0),Margin=new Thickness(0,12,0,0),Height=300};
            var view=new GridView();foreach(var col in new[]{"Proses","PID","RAM"})view.Columns.Add(new GridViewColumn{Header=col,Width=col=="Proses"?290:105,DisplayMemberBinding=new System.Windows.Data.Binding(col)});
            list.View=view;page.Children.Add(list);RefreshList();
        } else if(index==2){
            string[] names={"Jalankan saat masuk Windows","Keluar saat jendela ditutup","Trim working set setiap 5 menit","Bersihkan cache sistem setiap 5 menit","Trim working set saat RAM melebihi 80%","Bersihkan cache sistem saat RAM melebihi 80%"};
            page.Children.Add(Label("Perilaku aplikasi",20,Foreground));
            for(int i=0;i<6;i++){int n=i;if(i==2)page.Children.Add(Label("Pembersihan otomatis",20,Foreground));
                var check=new CheckBox{Content=names[i],IsChecked=options[i],Foreground=Foreground,Margin=new Thickness(2,7,0,7),FontSize=15};
                check.Click+=(s,e)=>{bool on=check.IsChecked==true;try{
                    if(n==0)using(var k=Registry.CurrentUser.CreateSubKey(RunKey)){if(on)k.SetValue("TofuMemoryCleaner","\""+Forms.Application.ExecutablePath+"\"");else k.DeleteValue("TofuMemoryCleaner",false);}
                    else using(var k=Registry.CurrentUser.CreateSubKey(OptionsKey))k.SetValue("Option"+n,on?1:0);
                    options[n]=on;status.Text="Pengaturan disimpan.";
                }catch(Exception err){check.IsChecked=options[n];status.Text=err.Message;}};page.Children.Add(check);}
            page.Children.Add(Label("Saat mode latar aktif, buka kembali atau keluar lewat ikon di system tray.",13,muted));
        } else {page.Children.Add(Label("Tofu Memory Cleaner",27,Foreground));page.Children.Add(Label("Versi 1.0   /   TofuCheers",15,mint));page.Children.Add(Label("Monitor RAM dan utilitas memori Windows. Statistik dihitung sejak aplikasi dibuka.",16,muted));}
    }
    bool Confirm(string text){return MessageBox.Show(this,text,Title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;}
    sealed class Row {public string Proses{get;set;}public int PID{get;set;}public long Bytes{get;set;}public string RAM{get{return (Bytes/1048576.0).ToString("N1")+" MiB";}}}
    void RefreshList(){
        var rows=new List<Row>();foreach(var p in Process.GetProcesses())using(p){try{rows.Add(new Row{Proses=p.ProcessName,PID=p.Id,Bytes=p.WorkingSet64});}catch(InvalidOperationException){}catch(Win32Exception){}}
        list.ItemsSource=rows.OrderByDescending(r=>r.Bytes).ToList();nextList=clock.Elapsed+TimeSpan.FromSeconds(6);
    }
    WindowsMemory.Status last;
    void Render(){
        if(count==0)return;percentage.Text=last.Load+"%";usage.Text=String.Format("{0:N2} GiB terpakai  /  {1:N2} GiB total", (last.Total-last.Available)/1073741824.0,last.Total/1073741824.0);
        stats.Text=String.Format("Min {0:N1}  /  Rata-rata {1:N1}  /  Maks {2:N1} GiB\nMemori committed   {3:N1} / {4:N1} GiB",min,sum/count,max,(last.CommitLimit-last.CommitAvailable)/1073741824.0,last.CommitLimit/1073741824.0);
        var points=new PointCollection();int n=60-history.Count;foreach(double load in history)points.Add(new Point(n++*600.0/59,61-load*0.6));line.Points=points;
    }
    void Sample(bool auto){
        last=WindowsMemory.Read();double used=(last.Total-last.Available)/1073741824.0;count++;sum+=used;min=Math.Min(min,used);max=Math.Max(max,used);history.Enqueue(last.Load);if(history.Count>60)history.Dequeue();
        if(current==0)Render();if(current==1 && IsVisible && clock.Elapsed>=nextList)RefreshList();
        if(!auto||busy)return;
        bool trim=(options[2]||options[4] && last.Load>80) && clock.Elapsed>=nextTrim;
        bool cache=(options[3]||options[5] && last.Load>80) && clock.Elapsed>=nextCache;
        if(trim||cache){if(trim)nextTrim=clock.Elapsed+TimeSpan.FromMinutes(5);if(cache)nextCache=clock.Elapsed+TimeSpan.FromMinutes(5);
            Run(()=>{string a=trim?WindowsMemory.Trim():"";try{return (a+" "+(cache?WindowsMemory.Cache():"")).Trim();}catch(Exception err){return (a+" "+err.Message).Trim();}});}
    }
    async void Run(Func<string> operation){if(busy){status.Text="Tunggu sampai tugas sebelumnya selesai.";return;}busy=true;status.Text="Sedang memproses...";try{status.Text=await Task.Run(operation);}catch(Exception e){status.Text=e.Message;}finally{busy=false;}}
    internal void Verify(){Open(1);if(list.Items.Count==0 || last.Total==0)throw new Exception("Data unavailable");Open(2);Open(3);Open(0);Measure(new Size(785,610));Arrange(new Rect(0,0,785,610));UpdateLayout();}
    [STAThread] static int Main(string[] args){bool test=args.Contains("--self-test");try {var app=new Application();var main=new Cleaner(test);if(test){main.Verify();main.Close();return 0;}app.SessionEnding+=(s,e)=>main.EndSession();return app.Run(main);}catch(Exception err){if(test)System.IO.File.WriteAllText("test-error.txt",err.ToString());else MessageBox.Show(err.Message,"Tofu Memory Cleaner");return 1;}}
}



