using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
namespace NoxHub;
public partial class MainWindow
{
    bool neonReady,neonDisabled;
    double neonLastPhase=-1;
    ScrollBar? neonScrollBar;
    static readonly Color[] NeonPalette={Color.FromRgb(239,75,201),Color.FromRgb(167,125,249),Color.FromRgb(39,226,238)};
    void SetupNeonWhenVisible()
    {
        // A failure in a purely decorative feature must never prevent the dashboard from opening.
        Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
            if(closing||!IsLoaded||neonReady)return;
            try
            {
                HubScroll.ApplyTemplate();
                neonScrollBar=HubScroll.Template.FindName("PART_VerticalScrollBar",HubScroll) as ScrollBar;
                if(neonScrollBar!=null)
                {
                    neonScrollBar.ApplyTemplate();
                    // Programmatic, narrowly scoped style. Only the main scroll bar is customized.
                    var thumbFactory=new FrameworkElementFactory(typeof(Border));
                    thumbFactory.SetValue(Border.CornerRadiusProperty,new CornerRadius(4));
                    thumbFactory.SetValue(Border.MarginProperty,new Thickness(2));
                    thumbFactory.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
                    var thumbStyle=new Style(typeof(Thumb));
                    thumbStyle.Setters.Add(new Setter(Control.TemplateProperty,new ControlTemplate(typeof(Thumb)){VisualTree=thumbFactory}));
                    if(neonScrollBar.Template.FindName("PART_Track",neonScrollBar) is Track track&&track.Thumb!=null)
                    {
                        track.Thumb.Style=thumbStyle;
                        track.Thumb.Background=CreateNeonBrush(0);
                        neonScrollBar.Width=12;
                    }
                }
                neonReady=true;
                HubScroll.ScrollChanged+=OnNeonScroll;
                ApplyNeon();
            }
            catch(Exception){neonDisabled=true;}
        }));
    }
    void OnNeonScroll(object sender,ScrollChangedEventArgs e)
    {
        if(neonDisabled||!neonReady||!ReferenceEquals(e.OriginalSource,HubScroll)||e.VerticalChange==0)return;
        try{ApplyNeon();}
        catch(Exception){neonDisabled=true;HubScroll.ScrollChanged-=OnNeonScroll;}
    }
    void ApplyNeon()
    {
        double range=HubScroll.ScrollableHeight,offset=HubScroll.VerticalOffset;
        if(!double.IsFinite(range)||!double.IsFinite(offset))return;
        double phase=range>0?Math.Clamp(offset/range,0,1)*2:0;
        if(Math.Abs(phase-neonLastPhase)<.00001)return;
        var brush=CreateNeonBrush(phase);
        Frame.BorderBrush=brush;
        NeonLogo.Stroke=brush;
        NeonDivider.Background=brush;
        if(neonScrollBar!=null&&neonScrollBar.Template.FindName("PART_Track",neonScrollBar) is Track track&&track.Thumb!=null)track.Thumb.Background=brush;
        neonLastPhase=phase;
    }
    static LinearGradientBrush CreateNeonBrush(double phase)
    {
        var brush=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,1)};
        int offset=(int)Math.Floor(phase);
        double t=phase-offset;
        for(int i=0;i<NeonPalette.Length;i++)
        {
            var a=NeonPalette[(i+offset)%NeonPalette.Length];
            var b=NeonPalette[(i+offset+1)%NeonPalette.Length];
            byte Blend(byte x,byte y)=>(byte)Math.Round(x+(y-x)*t);
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(Blend(a.R,b.R),Blend(a.G,b.G),Blend(a.B,b.B)),i*.5));
        }
        brush.Freeze();
        return brush;
    }
}
