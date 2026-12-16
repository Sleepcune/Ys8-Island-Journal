using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
namespace Ys8Gear {
 internal static class Scene {
    // Original vector panorama, drawn once at startup. Immutable brushes and no animation.
    static SolidColorBrush Ink(string hex){return Editor.ColorOf("#"+hex);}
    static LinearGradientBrush Fade(string a,string b,double angle){
        return new LinearGradientBrush(Ink(a).Color,Ink(b).Color,angle);
    }
    static void Path(DrawingContext dc,string color,string data){dc.DrawGeometry(Ink(color),null,Geometry.Parse(data));}
    internal static DrawingImage Art(int theme=0){
        var group=new DrawingGroup();
        using(var dc=group.Open()){
            dc.PushClip(new RectangleGeometry(new Rect(0,0,952,142),19,19));
            dc.DrawRectangle(theme==2?Fade("FFA586","FFE5AB",87):theme==1?Fade("B7F1E5","F2FAD7",87):Fade("A9DDEB","FFF4CE",87),null,new Rect(0,0,952,142));
            dc.DrawEllipse(Ink("FFF6DB"),null,new Point(684,56),29,29);
            Path(dc,"B5FFFFFF","M425,41 Q452,26 475,31 Q485,25 502,29 Q526,12 548,25 Q577,23 593,33 L644,36 573,38 513,36 546,41Z M736,26 L753,23 Q767,12 787,19 Q808,0 838,13 L879,16 824,19 835,23Z");
            Path(dc,"B5D6D3","M381,89 L497,74 531,61 546,65 567,54 584,59 600,56 641,81 655,82 671,89 723,76 743,64 756,67 799,44 825,50 899,89Z");
            Path(dc,theme==2?"BA8191":theme==1?"75B99D":"77B9B9","M420,98 L502,88 539,72 565,77 580,65 604,71 637,86 678,94 722,90 763,73 775,78 794,63 811,72 849,52 924,94Z");
            dc.DrawRectangle(theme==2?Fade("F7A985","9B6985",89):theme==1?Fade("81DDB6","209774",89):Fade("7DCED0","229AA6",89),null,new Rect(0,91,952,52));
            Path(dc,"B4FAF9DD","M632,93 L731,93 692,96 700,98 664,99 690,100 735,102 681,104 715,106 646,108 685,104 658,102 668,100 624,98 682,96Z M677,111 L706,112 659,114Z M648,119 L682,118 701,120Z");
            for(int i=0;i<28;i++){
                double x=410+(i*131)%522,y=94+(i*37)%48;
                dc.DrawRoundedRectangle(Ink("65D7FFFF"),null,new Rect(x,y,8+i*13%49,0.65+i%2*0.45),1,1);
            }
            Path(dc,"368994","M367,112 L396,68 468,35 491,43 512,39 536,57 549,55 576,75 587,73 603,88 629,99 551,102 527,110Z");
            Path(dc,"235E70","M727,94 L751,86 770,86 773,81 793,79 801,62 822,54 830,41 852,46 875,25 889,23 904,7 948,10 962,65 956,124 897,115 846,106 833,100 783,98Z");
            Path(dc,"388B8A","M722,95 L769,83 785,78 793,79 796,63 820,53 826,37 844,42 855,33 878,22 894,12 912,11 906,23 875,33 841,61 832,76 805,82 792,90Z");
            Path(dc,theme==2?"554960":theme==1?"1B5E51":"1E5263","M795,135 L824,121 847,122 855,109 874,104 885,72 910,65 917,31 946,19 970,28 960,154 741,151Z");
            Path(dc,"D1E5D3","M798,70 L803,70 797,88 789,91Z M807,69 L809,71 804,84Z");
            Path(dc,"217575","M811,60 L811,34 816,34 816,45 825,45 825,31 830,31 830,28 838,28 838,37 840,37 840,47 831,56Z M850,41 L852,15 857,15 858,30 861,30 862,34Z");
            Path(dc,"9BC6B3","M811,34 L813,34 813,52 811,54Z M825,31 L828,31 828,45 825,45Z M852,15 L854,15 854,32 851,36Z");
            Path(dc,"164456","M873,112 Q901,81 926,74 Q912,79 888,111 Q908,94 930,94 Q897,104 880,127 Q919,106 955,106 L954,150 783,150 820,131 Q831,115 864,103 L845,125Z");
            Path(dc,"154456","M949,128 Q931,41 896,21 L900,19 Q937,33 961,113Z M899,24 Q891,12 845,30 Q863,9 888,14 Q864,-2 838,3 Q879,-17 899,10 Q903,-10 932,-11 Q907,3 906,12 Q940,1 958,18 Q926,12 908,22 Q929,22 945,55 Q918,26 903,27 Q891,39 879,62 Q880,35 894,23 Q875,24 857,48 Q866,23 899,24Z");
            Path(dc,"246878","M603,118 L645,118 636,124 612,123Z M624,87 L625,119 622,119Z");
            Path(dc,"FFFCF0","M620,89 Q613,104 602,115 L620,115Z M628,96 L629,115 642,115Z");
            Path(dc,"E68F70","M622,87 L607,90 622,92Z");
            Path(dc,"355E6E","M583,18 Q589,16 593,21 Q596,15 603,16 Q596,18 593,24 Q590,20 583,18Z M603,29 Q607,28 610,31 Q613,26 618,27 Q613,29 610,34Z M718,35 Q722,34 725,37 Q727,32 732,32 Q728,34 725,40Z");
            var veil=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0)};
            veil.GradientStops.Add(new GradientStop(Ink("F4FCFF").Color,0));
            veil.GradientStops.Add(new GradientStop(Ink(theme==2?"FFF7F1":theme==1?"F2FFF8":"F3FCFF").Color,.45));
            veil.GradientStops.Add(new GradientStop(Ink("00DDF6FA").Color,.66));
            dc.DrawRectangle(veil,null,new Rect(0,0,952,142));dc.Pop();
        }
        group.Freeze();return new DrawingImage(group);
    }
    internal static Grid Header(){
        var g=new Grid();g.Children.Add(new Image{Source=Art(),Stretch=Stretch.Fill,IsHitTestVisible=false});return g;
    }
    internal static DrawingImage Emblem(){
        var group=new DrawingGroup();
        using(var dc=group.Open()){
            dc.DrawRoundedRectangle(Fade("107A8D","154E6E",65),null,new Rect(0,0,44,44),13,13);
            dc.DrawEllipse(null,new Pen(Ink("8AD9D7"),1),new Point(22,22),13,13);
            Path(dc,"FFFFFF","M22,3 L25,18 38,22 25,25 22,41 19,25 6,22 19,18Z");
            Path(dc,"65D1C4","M22,22 L22,41 25,25 38,22Z");
            dc.DrawEllipse(Ink("186382"),null,new Point(22,22),2.5,2.5);
        }
        group.Freeze();return new DrawingImage(group);
    }
 }
}
