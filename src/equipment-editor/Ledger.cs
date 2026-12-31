using System;
using System.Linq;

namespace Ys8Gear {
 internal static partial class Voyage {
    // Steam 9885278. Numeric IDs derived from item, invtable, mixitem2,
    // 3dicon, monslib, mons and drchara. No runtime table scan per redraw.
    static readonly int[] BookItems={
        1,2,3,4,5,6,7,8,9,10,12,13,31,32,33,34,35,36,37,38,55,56,57,58,59,60,
        61,62,79,80,81,82,83,84,85,100,101,102,103,104,105,118,119,120,121,131,133,134,135,136,137,138,
        140,141,142,151,152,153,154,155,156,157,158,159,160,161,162,163,164,165,166,167,168,169,170,171,172,173,
        174,175,176,177,178,179,180,181,182,183,184,185,186,187,188,189,190,191,192,193,194,195,196,197,198,199,
        200,201,202,203,204,205,206,207,208,209,210,211,212,213,214,215,216,221,222,223,224,225,226,227,228,229,
        230,231,232,233,234,235,236,237,238,239,240,241,242,243,244,245,251,252,253,254,255,256,257,258,259,260,
        261,262,266,267,268,269,270,271,272,273,274,275,276,281,282,283,284,285,286,287,288,289,290,291,292,293,
        300,301,302,303,305,306,307,308,310,311,312,313,315,316,317,318,320,321,322,323,325,326,327,328,400,401,
        402,403,404,405,419,420,421,422,423,424,425,436,437,438,439,440,441,442,443,444,445,446,457,459,460,461,
        462,463,464,465,466,476,478,479,484,485,486,497,498,499,500,501,503,504,505,506,507,510,511,512,513,514,
        515,516,520,521,522,523,524,525,526,527,528,530,531,532,533,535,536,537,538,540,541,542,543,544,545,546,
        547,548,549,550,551,552,553,554,555,559,560,561,562,563,564,565,569,570,571,572,573,574,575,576,577,578,
        579,580,583,584,585,586,587,588,590,591,592,593,594,600,601,602,603,604,605,606,607,608,609,610,611,612,
        613,614,620,628,629,630,631,632,633,634,635,636,637,638,639,640,641,642,643,644,645,646,647,648,649,650,
        651,652,653,671,672,673,674,685,686,687,688,689,690,691,692,693,694,695,696,697,735,736,737,738,739,740,
        741,742,743,744,745,750,751,752,753,754,755,760,761,762,763,770,771,772,773,774,775,776,777,778,779,780,
        781,782,783,784,785,786,787,788,789,790,792,794,795,796,800,801,802,803,804,805,806,807,808,809,810,811,
        812,813,814,815,816,817,818,819,820,821,822,823,824,825,826,827,828,829,830,
    };
    static readonly int[] Materials={
        300,301,302,303,305,306,307,308,310,311,312,313,315,316,317,318,320,321,322,323,325,326,327,328,400,401,
        402,403,404,405,419,420,421,422,423,424,425,436,437,438,439,440,441,442,443,444,445,446,457,459,460,461,
        462,463,464,465,466,476,478,479,484,485,486,497,498,499,
    };
    static readonly int[] BestWeapons={
        23,24,25,26,27,28,29,30,47,48,49,50,51,52,53,54,71,72,73,74,75,76,77,78,93,94,
        95,96,97,98,99,112,113,114,115,116,117,127,128,129,130,
    };
    static readonly int[] SmithChain={
        1,2,3,4,5,6,7,8,31,32,33,34,35,36,37,38,55,56,57,58,59,60,61,62,79,80,
        81,82,83,84,85,100,101,102,103,104,105,118,119,120,121,
    };
    static readonly int[] Bestiary={
        14,8,9,3,13,5,7,33,10,11,20,21,22,15,19,16,17,18,6,23,24,32,25,2,4,51,
        26,117,118,46,35,176,179,52,177,178,50,49,119,120,121,28,27,132,36,37,39,40,56,57,55,45,
        47,131,48,61,58,53,60,59,38,1,83,123,122,54,65,71,70,72,29,30,84,85,114,116,115,80,
        82,79,81,64,63,62,66,67,34,68,125,124,126,127,73,75,74,76,128,129,130,86,87,88,89,90,
        91,92,93,104,105,106,107,108,109,110,111,112,113,95,94,96,97,99,98,101,100,103,102,164,165,145,
        133,144,141,134,135,140,143,142,138,137,136,139,146,147,148,204,12,222,211,190,212,213,191,214,192,223,
        227,224,225,193,196,216,194,215,218,197,217,195,77,203,221,219,220,198,206,208,209,210,200,201,160,31,
        161,163,162,41,42,43,44,226,229,228,155,156,154,149,157,158,150,159,151,152,153,180,181,182,183,184,
        185,186,187,188,189,230,231,232,202,233,234,236,
    };
    static readonly int[] ParentEntry={
        -1,-1,-1,-1,-1,35,-1,-1,-1,-1,-1,10,10,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,23,-1,
        -1,-1,-1,13,-1,-1,-1,-1,33,-1,-1,-1,-1,-1,-1,-1,-1,-1,43,-1,7,14,13,
    };
    static readonly int[] NoteCount={
        0,4,4,4,4,0,3,3,3,3,1,0,0,3,2,3,3,3,3,3,3,3,3,3,0,3,
        3,3,3,0,3,3,2,2,0,4,2,2,2,2,1,1,1,2,0,2,0,0,0,
    };
    internal static bool Obtained(IslandSave s,int id){
        return (s.Raw[0xc0b4+id/4] & (1<<(2*(id%4))))!=0;
    }
    static string FromItems(IslandSave s,int[] list,string title){
        int got=0;
        foreach(int id in list)if(Obtained(s,id))got++;
        return title+" "+got+" / "+list.Length;
    }
    // Variants share an entry. Combine their note bits once per person.
    static int Notes(IslandSave s,int i){
        int value=0;
        for(int k=1;k<ParentEntry.Length;k++){
            if(k!=i && ParentEntry[k]!=i)continue;
            int mask=(s.Get(6855+k/6)>>(5*(k%6)))&31;
            if((mask&1)!=0)value|=mask;
        }
        return value;
    }
    static string Notebook(IslandSave s){
        int found=0,required=0;
        for(int i=1;i<NoteCount.Length;i++){
            int parent=ParentEntry[i],count=NoteCount[parent<0?i:parent];
            if(parent>=0)continue;
            required+=1+count;
            int bits=Notes(s,i);
            if((bits&1)==0)continue;
            for(int j=0;j<=count;j++)if((bits&(1<<j))!=0)found++;
        }
        return "人物与补充笔记 "+found+" / "+required;
    }
    // 5 groups of three nibbles. Match game scoring including initial levels.
    static string Defense(IslandSave s){
        ulong v=(uint)s.Get(6923)|((ulong)(uint)s.Get(6924)<<32);
        int score=-10;
        for(int i=0;i<5;i++,v>>=12){
            int a=(int)v&15,b=(int)(v>>4)&15;
            score+=(i==0?1:i==1?a+4:a)+(i==0?b:b+1);
            if(i!=0 && (v&0xf00)!=0)score++;
        }
        return "防卫建设积分 "+Math.Max(score,0)+" / 36";
    }
    static string Battles(IslandSave s,int n){
        int wins=0,top=0,first=n==27?19:1,last=n==27?27:17;
        for(int id=first;id<=last;id++){
            for(int j=0;j<32;j++){
                int at=0x41c0c+16*j;
                if(s.Raw[at]!=id)continue;
                int rank=s.Raw[at+1]&15;
                if(rank>=5)top++;
                if(rank>1)wins++;
                break;
            }
        }
        if(n==25)return "S 级迎击 "+top+" 场  ·  至少 1 场";
        return (n==26?"迎击战 ":"压制战 ")+wins+" / "+(last-first+1);
    }
    static string Mastery(IslandSave s){
        int learned=0,maxed=0,total=0;
        for(int i=0;i<6;i++)for(int j=0;j<SkillTable.Names[i].Length;j++){
            int at=0x684+0x19c*i+12*j;
            total++;
            if(BitConverter.ToInt16(s.Raw,at)!=i*62+j+1)continue;
            int rank=BitConverter.ToInt32(s.Raw,at+4);
            if(rank>0)learned++;
            if(rank>=3)maxed++;
        }
        return "满级 "+maxed+" / "+total+"  ·  已学 "+learned;
    }
    static string ExtraHint(IslandSave s,int n){
        switch(n){
        case 2:return FromItems(s,BookItems,"曾获得的计入道具");
        case 4:return Notebook(s);
        case 7:return "魔物图鉴 "+Bestiary.Count(i=>s.Raw[0xbfb4+i]>0 && s.Raw[0xbfb4+i]<128)+" / "+Bestiary.Length;
        case 8:return FromItems(s,Materials,"普通与稀有素材");
        case 10:
            int seen=0;
            for(int i=0xc1b0;i<0xc1b0+1600*36;i+=36)if(BitConverter.ToInt16(s.Raw,i)==14)seen++;
            return "景点图标 "+seen+" / 24";
        case 12:return Defense(s);
        case 15:return "顶级强化记录 "+BestWeapons.Count(id=>Obtained(s,id))+" 把  ·  至少 1 把";
        case 16:return FromItems(s,SmithChain,"六人武器强化路线");
        case 18:return "魔物击败数 "+s.Get(538)+" / 2000";
        case 19:return "古代种击败数 "+s.Get(526)+" / 100";
        case 25:case 26:case 27:return Battles(s,n);
        case 28:return Mastery(s);
        case 38:return s.Get(1926)!=0?"已记录守护者击败事件":"尚无守护者击败记录";
        case 39:return s.Get(1956)!=0?"已记录隐藏首领击败事件":"尚无隐藏首领击败记录";
        case 41:return s.Get(681)!=0 || s.Get(685)!=0 || s.Get(621)!=0?"已进入冒险剧情":"已建档，未见后续剧情标记";
        case 42:return s.Get(685)!=0 || s.Get(621)!=0?"已通过序章":"尚无序章结束记录";
        case 53:return "试炼阶段 "+Enumerable.Range(7402,6).Count(i=>s.Get(i)!=0)+" / 6  ·  "+(s.Get(7407)!=0?"已到终点":"尚未到达终点");
        default:return CacheOnly;
        }
    }
 }
}
