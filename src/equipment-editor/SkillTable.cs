// Generated from the local skill table and checked against all 72 compiled thresholds.
namespace Ys8Gear {
    internal static class SkillTable {
        internal static readonly string[][] Names={
            new[]{"音速滑击","弧光剑波","扬空斩","剑气爆发","剑光一闪","冲天陀螺","天际驱动","龙卷剑","凝光斫断","利剑猛攻","棘刺之雨","勇猛冲锋"},
            new[]{"飞刀狙击","朝阳破晓","连环穿刺","崩解刺针","昏眩突刺","闪电冲锋","风精之吻","索命电光","飞鹰俯刺","连环风暴","绝伦震撼","致命袭击"},
            new[]{"大浪","大地锚击","狂野表现","狂风拳","漩涡击","大撞角","暴力打击","拖网","扬锚崩解","汹涌波涛","奔腾怒流","螺旋锚"},
            new[]{"火爆霰弹","剧毒弹","筋斗踢","撼地击","罪恶袭击","三重轰炸","审判","机巧反击","弹雨突击","连珠快砲","引爆枪击","烈火焚烬"},
            new[]{"野性旋击","自制陷阱","螺旋牙击","窃盗撞击","猛火挥打","大回旋","荆棘窜刺","猛兽突击","绿鞭敲击","刚爆三段","螺旋俯冲","龙骨镖"},
            new[]{"双重利刃","音速斩空","喷射元素","龙气","地龙击","双月斩","回力锋刃","魔龙波","旋风回击","冰封领域","奏轮舞步","爆发水弹"},
        };
        internal static int Second(int n){return n<4?215:n<9?160:120;}
        internal static int Max(int n){return n<4?670:n<9?500:300;}
        internal static int Rank(int n,int points){return points>=Max(n)?3:points>=Second(n)?2:1;}
    }
}
