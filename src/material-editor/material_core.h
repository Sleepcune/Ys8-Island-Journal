#pragma once
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <array>
#include <cstdint>
#include <string>
#include <vector>
namespace material {
constexpr std::size_t SaveSize=819200;
struct Category { const wchar_t* name; std::size_t first; };
constexpr std::array<Category,28> Categories{{
    {L"兽骨",0},{L"皮革",4},{L"黏液",8},{L"木材",12},{L"草叶与花",16},{L"矿石",20},
    {L"稀有兽材",24},{L"稀有采集",29},{L"基础食材",32},{L"贝类与肉",37},{L"蔬菜",41},{L"钓鱼",47},
    {L"回复果实",48},{L"复活果实",52},{L"瓶装药剂",56},{L"战斗药品",61},
    {L"异常治疗",66},{L"经验与万能药",72},{L"能力灵药",77},{L"料理一",81},
    {L"料理二",87},{L"饮品与杂货",93},{L"稀有兽材二",96},{L"稀有兽材三",102},
    {L"稀有兽材四",108},{L"龙类与异界",114},{L"稀有矿物",120},{L"稀有植物",125},
}};
constexpr std::size_t OriginalItemCount=24,ItemCount=130,MaxCategoryItems=6;
constexpr std::size_t category_end(std::size_t category){
    return category+1<Categories.size()?Categories[category+1].first:ItemCount;
}
constexpr std::size_t item_category(std::size_t index){
    for(std::size_t category=1;category<Categories.size();++category){
        if(index<Categories[category].first)return category-1;
    }
    return Categories.size()-1;
}
constexpr std::array<int,ItemCount> Ids{{
    300,301,302,303,305,306,307,308,310,311,312,313,
    315,316,317,318,320,321,322,323,325,326,327,328,
    400,401,402,403,404,419,438,439,
    600,601,602,603,604,605,606,607,608,609,610,611,612,613,614,628,
    530,531,532,533,535,536,537,538,
    500,501,503,504,505,506,507,508,509,528,
    510,511,512,513,514,515,516,520,521,522,527,523,524,525,526,
    550,551,552,553,554,555,560,561,562,563,564,565,559,580,620,
    405,420,421,422,423,424,425,440,441,442,443,444,
    445,446,460,461,462,463,464,465,466,484,485,486,
    436,437,476,478,498,457,459,479,497,499,
}};
constexpr std::array<const wchar_t*,ItemCount> Names{{
    L"轻盈骨头",L"坚固骨头",L"凶兽骨头",L"上古骨头",
    L"薄皮革",L"粗厚皮革",L"凶兽的皮革",L"上古皮革",
    L"混浊黏液",L"清澈黏液",L"光泽黏液",L"上古黏液",
    L"柔韧小枝",L"鲜艳木材",L"温暖木材",L"上古木材",
    L"小型草叶",L"漂亮花朵",L"光辉草叶",L"上古花朵",
    L"奇妙矿块",L"铁矿石",L"玻璃陨石矿",L"理晶石",
    L"暴兽爪",L"风切羽",L"坚牢壳",L"柔质纤维",L"瓜拉尼加的钳",
    L"毛地黄叶",L"钟乳石",L"拉泰卡树脂",
    L"岩盐",L"蜂蜜",L"赛连麦",L"山鸟蛋",L"白露茸",
    L"穆阿尔贝",L"红肉",L"白肉",L"始原肉",
    L"红椒",L"茄子",L"包心菜",L"闪耀玉米",L"女王番茄",L"国王南瓜",
    L"鱼饵",
    L"库鲁果实",L"椰子",L"芒果",L"龙树果实",
    L"库鲁丰果",L"完熟椰子",L"完熟芒果",L"龙树宝果",
    L"治愈药水",L"全愈药水",L"苏生药",L"大树露珠",L"月之泪",
    L"奋迅水",L"霸王水",L"回复药",L"全愈药",L"百兽药水",
    L"解毒药",L"眼药水",L"解麻药",L"解冻药",L"灭火药",L"止血药",
    L"万能药",L"甘甜妙药",L"苦涩妙药",L"隐者的妙药",L"修行者的秘药",
    L"力量灵药",L"防御灵药",L"生命灵药",L"鬼神灵香",
    L"海鲜汤",L"蘑菇欧姆蛋",L"厚肉炖蔬菜",L"彩色煎鱼",L"海鲜咸派",L"包心菜卷",
    L"肉卷蘑菇",L"炸鱼",L"海盗大餐",L"豪华凉拌菜",L"真心肉酱面",L"国王南瓜派",
    L"清爽蔬菜汁",L"驱虫剂",L"空瓶",
    L"布尔弗洛顿的黏液",L"剑尖牙",L"斩钢羽",L"邪纹壳",L"光彩鳞",L"沙罗曼蛇的皮",
    L"扎斯螯蝎的尾巴",L"雷霆爪",L"苍穹羽",L"金刚壳",L"刚质纤维",L"苦藤汁",
    L"理力装甲",L"龙鳞",L"阳光牙",L"月影翼",L"星晶甲",L"强酸辛苦液",
    L"多瓦尼库鲁的甲壳",L"丹迪尔的暴角",L"闪龙大牙",L"异界灵骨",L"异界灵皮",L"刚龙重壳",
    L"大颗珍珠",L"萤石",L"虹色宝石",L"龙纹岩",L"纯太阳钢",
    L"月光草",L"里姆之花",L"大树宝枝",L"里维拉的不灭花",L"奥拉草",
}};
constexpr int edit_limit(std::size_t index){
    const auto id=Ids[index];
    if((id>=550&&id<=555)||(id>=560&&id<=565))return 9;
    return index<OriginalItemCount?999:99;
}
constexpr bool valid_catalog(){
    if(Categories.front().first!=0)return false;
    for(std::size_t group=0;group<Categories.size();++group){
        const auto size=category_end(group)-Categories[group].first;
        if(!size||size>MaxCategoryItems)return false;
    }
    for(std::size_t index=0;index<ItemCount;++index){
        if(!Names[index]||!Ids[index])return false;
        for(std::size_t prior=0;prior<index;++prior)if(Ids[index]==Ids[prior])return false;
    }
    return true;
}
static_assert(valid_catalog());
using Bytes=std::vector<std::uint8_t>;
struct Row { int quantity=0; bool obtained=false,editable=false; int edit_limit=999; };
using Rows=std::array<Row,ItemCount>;
using Quantities=std::array<int,ItemCount>;
inline int maximum_quantity(const Row& row){return row.quantity>row.edit_limit?row.quantity:row.edit_limit;}
inline bool valid_quantity(const Row& row,int quantity){
    if(!row.editable)return quantity==row.quantity;
    return quantity>=(row.quantity==0?0:1)&&quantity<=maximum_quantity(row);
}
bool parse(const Bytes&,Rows&,std::wstring&);
bool edit_copy(const Bytes&,const Quantities&,Bytes&,std::wstring&);
bool load_file(const std::wstring&,Bytes&,std::wstring&);
bool output_is_allowed(const std::wstring&,std::wstring&,std::wstring&);
bool write_new(const std::wstring&,const Bytes&,std::wstring&);
}
