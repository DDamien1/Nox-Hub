using System.IO;
using System.Windows;
using System.Windows.Threading;
namespace NoxHub;
public partial class App : Application
{
    bool reporting;
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandled;
        try
        {
            base.OnStartup(e);
            var window=new MainWindow();
            MainWindow=window;
            window.Show();
        }
        catch(Exception ex)
        {
            Report(ex);
            Shutdown(-1);
        }
    }
    void OnUnhandled(object sender,DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled=true;
        Report(e.Exception);
        Shutdown(-1);
    }
    void Report(Exception ex)
    {
        if(reporting)return;
        reporting=true;
        string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NoxHub","startup-error.txt");
        string location="";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path,DateTimeOffset.Now.ToString("O")+Environment.NewLine+"NOX Hub 2.1.3"+Environment.NewLine+ex);
            location="\n\nJournal local : "+path;
        }
        catch{}
        MessageBox.Show("NOX Hub a rencontré une erreur :\n"+ex.GetBaseException().Message+location,"NOX Hub",MessageBoxButton.OK,MessageBoxImage.Error);
    }
}
