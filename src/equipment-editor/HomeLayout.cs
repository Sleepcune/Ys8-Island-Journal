// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
namespace Ys8Gear {
 internal sealed partial class Workshop {
    const string HomeFile="home-layout51.txt";
    readonly Grid homeGrid=new Grid();
    readonly Border layoutSheet=new Border{Visibility=Visibility.Collapsed,CornerRadius=new CornerRadius(16),Background=Editor.ColorOf("#CEDEEFF3")};
    readonly string[] cardTitles={"状态恢复","战斗设置","游戏速度","经验倍率"};
    readonly string[] cardMarks={"\uE95E","\uE713","\uEC4A","\uE9D9"};
    int[] homeOrder={0,1,2,3};
    int visibleCards=15;
    static bool ValidLayout(int[] values){
        return values.Length==5 && values[4]>0 && values[4]<=15 && values.Take(4).OrderBy(i=>i).SequenceEqual(new[]{0,1,2,3});
    }
    void LoadLayout(){
        try{
            string file=Path.Combine(Preferences,HomeFile);
            if(File.Exists(file) && new FileInfo(file).Length<96){
                var values=File.ReadAllLines(file).Select(int.Parse).ToArray();
                if(ValidLayout(values)){homeOrder=values.Take(4).ToArray();visibleCards=values[4];}
            }
        }catch(Exception){Say("布局文件无法读取，已使用默认布局。",true);}
        pages.Children.Add(layoutSheet);
        PreviewKeyDown+=(s,e)=>{
            if(layoutSheet.Visibility!=Visibility.Visible)return;
            if(e.Key==Key.Escape){layoutSheet.Visibility=Visibility.Collapsed;e.Handled=true;}
            if(e.Key==Key.K && Keyboard.Modifiers==ModifierKeys.Control)layoutSheet.Visibility=Visibility.Collapsed;
        };
    }
    void ArrangeHome(bool compact){
        homeGrid.Children.Clear();homeGrid.RowDefinitions.Clear();homeGrid.ColumnDefinitions.Clear();
        foreach(var w in new[]{1,10,1})homeGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=w==1?new GridLength(1,GridUnitType.Star):new GridLength(w)});
        var visible=homeOrder.Where(i=>(visibleCards & (1<<i))!=0).ToArray();
        for(int i=0;i<visible.Length;i+=2){
            if(i>0)homeGrid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(14)});
            bool big=visible.Skip(i).Take(2).Any(id=>id<2);
            homeGrid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(big?1:0.41,GridUnitType.Star),
                MinHeight=big?(compact?235:276):(compact?100:115)});
        }
        for(int i=0;i<visible.Length;i++){
            var b=homeCards[visible[i]];
            Grid.SetColumn(b,i%2*2);Grid.SetColumnSpan(b,i%2==0 && i+1==visible.Length?3:1);
            Grid.SetRow(b,i/2*2);homeGrid.Children.Add(b);
        }
        homeScroll.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
    }
    static void ShiftPage(List<int> list,int index,int delta){
        if(index<0 || index>=list.Count || index+delta<0 || index+delta>=list.Count)return;
        int id=list[index];list.RemoveAt(index);list.Insert(index+delta,id);
    }
    void EditHome(){
        var order=homeOrder.ToList();var chosen=pins.ToList();int mask=visibleCards;
        var cards=new StackPanel();var favorites=new StackPanel();
        var hint=Sub("按从左到右、从上到下的顺序排列。");
        var picker=Pick();picker.ItemsSource=names.Where((n,i)=>i!=10).ToArray();picker.SelectedIndex=0;
        Action draw=null;
        Func<List<int>,int,bool,Button> move=(items,i,up)=>{
            int dir=up?-1:1;
            var b=Do(up?"↑":"↓",()=>{ShiftPage(items,i,dir);draw();});b.Height=31;
            b.ToolTip=up?"向前移动":"向后移动";b.IsEnabled=i+dir>=0 && i+dir<items.Count;return b;
        };
        draw=()=>{
            cards.Children.Clear();favorites.Children.Clear();
            for(int n=0;n<order.Count;n++){
                int i=n,id=order[i];
                var cb=Check(cardTitles[id]);cb.IsChecked=(mask&(1<<id))!=0;
                cb.Click+=(s,e)=>{int next=mask^(1<<id);if(next==0){cb.IsChecked=true;hint.Text="至少保留一张功能卡。";return;}mask=next;};
                var row=Row("22,*,36,36",UiGlyph(cardMarks[id],16,accents[theme]),cb,move(order,i,true),move(order,i,false));
                row.Margin=new Thickness(0,6,0,6);cards.Children.Add(row);
            }
            for(int n=0;n<chosen.Count;n++){
                int i=n,id=chosen[i];
                var remove=Do("×",()=>{chosen.RemoveAt(i);draw();});remove.Height=31;remove.ToolTip="取消固定";
                var row=Row("*,36,36,36",T(names[id],14),move(chosen,i,true),move(chosen,i,false),remove);
                row.Margin=new Thickness(0,6,0,6);favorites.Children.Add(row);
            }
            if(chosen.Count==0)favorites.Children.Add(Sub("还没有固定入口。"));
        };
        var add=Do("添加",()=>{
            int id=Array.IndexOf(names,picker.SelectedItem as string);
            if(id<0 || id==10)return;
            if(chosen.Contains(id)){hint.Text="已在常用入口中。";return;}
            if(chosen.Count>=4){hint.Text="最多固定四个入口，请先移除一个。";return;}
            chosen.Add(id);draw();
        });
        var left=PanelCard(T("功能卡片",17),cards,Sub("取消勾选只会隐藏卡片。"));
        var right=PanelCard(T("常用入口",17),favorites,Row("*,65",picker,add));
        var reset=Do("恢复默认",()=>{chosen=new List<int>{0,5,8};order=new List<int>{0,1,2,3};mask=15;draw();hint.Text="保存后应用默认布局。";});
        var save=Do("保存布局",()=>{
            StoreText(HomeFile,order.Concat(new[]{mask}).Select(i=>i.ToString()).ToArray());
            try{StoreText("dashboard45.txt",chosen.Select(i=>i.ToString()).ToArray());}
            catch{StoreText(HomeFile,homeOrder.Concat(new[]{visibleCards}).Select(i=>i.ToString()).ToArray());throw;}
            homeOrder=order.ToArray();visibleCards=mask;pins.Clear();pins.AddRange(chosen);ShowPins();ArrangeHome(bulletin.Children.Count!=0);
            layoutSheet.Visibility=Visibility.Collapsed;Say("首页布局已保存。");
        },true);
        var body=Stack(Row("*,112",T("首页布局",22),reset),Row("*,*",left,right),
            Row("*,91,113",hint,Do("取消",()=>layoutSheet.Visibility=Visibility.Collapsed),save));
        var sheet=Editor.Card(body);sheet.Width=731;sheet.VerticalAlignment=VerticalAlignment.Center;
        sheet.Background=Editor.ColorOf("#F0F8FB");sheet.Padding=new Thickness(22,22,22,9);
        layoutSheet.Child=sheet;draw();layoutSheet.Visibility=Visibility.Visible;
    }
 }
}
