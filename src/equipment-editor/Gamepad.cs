// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.IO;
namespace Ys8Gear {
 internal sealed class PadState {
    [StructLayout(LayoutKind.Sequential)]
    internal struct Sample {
        internal uint packet;
        internal ushort buttons;
        internal byte lt,rt;
        internal short x,y,rx,ry;
    }
    [DllImport("xinput1_4.dll",EntryPoint="XInputGetState")]static extern uint ReadNew(uint index,out Sample state);
    [DllImport("xinput9_1_0.dll",EntryPoint="XInputGetState")]static extern uint ReadOld(uint index,out Sample state);
    bool legacy,unsupported,held,primed;
    int prior,direction;
    long repeat,started=-1,probe;
    int device=-1;
    internal enum Command { None,Open,Accept,Back,Left,Right,Up,Down }
    internal static int Move(int index,Command cmd){
        switch(cmd){
            case Command.Left:return index%3==0?index:index-1;
            case Command.Right:return index%3==2?index:index+1;
            case Command.Up:return index<3?index:index-3;
            case Command.Down:return index>=6?index:index+3;
            default:return index;
        }
    }
    internal void Reset(){held=false;primed=false;started=-1;direction=prior=0;}
    internal Command Decode(Sample s,long ms,bool menu){
        int keys=s.buttons;
        bool chord=(keys&0xC0)==0xC0;
        int edge=primed?keys&~prior:0;prior=keys;primed=true;
        if(!chord){held=false;started=-1;}
        else{
            if(started<0)started=ms;
            if(!held && ms-started>=420){held=true;return menu?Command.Back:Command.Open;}
            return Command.None;
        }
        if(!menu){direction=0;return Command.None;}
        if((edge&0x2000)!=0)return Command.Back;
        if((edge&0x1000)!=0)return Command.Accept;
        int next=(keys&1)!=0?1:(keys&2)!=0?2:(keys&4)!=0?3:(keys&8)!=0?4:0;
        if(next==0){
            if(Math.Abs((int)s.x)>Math.Abs((int)s.y))next=s.x>17600?4:s.x< -17600?3:0;
            else next=s.y>17600?1:s.y< -17600?2:0;
        }
        if(next==0){direction=0;return Command.None;}
        if(next==direction && ms<repeat)return Command.None;
        repeat=ms+(next==direction?155:390);direction=next;
        return next==1?Command.Up:next==2?Command.Down:next==3?Command.Left:Command.Right;
    }
    uint Read(uint id,out Sample sample){
        if(!legacy)try{return ReadNew(id,out sample);}catch(DllNotFoundException){legacy=true;}catch(EntryPointNotFoundException){legacy=true;}
        return ReadOld(id,out sample);
    }
    internal bool Due{get{return !unsupported && System.Diagnostics.Stopwatch.GetTimestamp()*1000L/System.Diagnostics.Stopwatch.Frequency>=probe;}}
    internal Command Poll(bool menu){
        long now=System.Diagnostics.Stopwatch.GetTimestamp()*1000L/System.Diagnostics.Stopwatch.Frequency;
        if(unsupported || now<probe)return Command.None;
        Sample s;
        try{
            if(device>=0){
                if(Read((uint)device,out s)==0)return Decode(s,now,menu);
                device=-1;Reset();
            }
            for(uint i=0;i<4;i++)if(Read(i,out s)==0){device=(int)i;return Decode(s,now,menu);}
            probe=now+3500;
        }catch(DllNotFoundException){unsupported=true;}catch(EntryPointNotFoundException){unsupported=true;}
        return Command.None;
    }
 }
 internal sealed partial class Workshop {
    readonly PadState pad=new PadState();
    bool padEnabled=true;
    Action<PadState.Command> quickMove;
    void LoadPad(){
        try{string p=Path.Combine(Preferences,"controller51.txt");if(File.Exists(p))padEnabled=File.ReadAllText(p).Trim()=="1";}catch(IOException){padEnabled=false;}catch(UnauthorizedAccessException){padEnabled=false;}
    }
    CheckBox ControllerOption(){
        var choice=Check("手柄导航");choice.IsChecked=padEnabled;
        choice.ToolTip="XInput 手柄同时按住左右摇杆约半秒。方向键或左摇杆选择，A 确认，B 返回。";
        RoutedEventHandler change=(s,e)=>{
            padEnabled=choice.IsChecked==true;pad.Reset();
            try{StoreText("controller51.txt",new[]{padEnabled?"1":"0"});Say(padEnabled?"手柄导航已开启。":"已关闭手柄导航。");}
            catch(Exception){Say("手柄偏好仅在本次有效。",true);}
        };
        choice.Checked+=change;choice.Unchecked+=change;return choice;
    }
 }
}
