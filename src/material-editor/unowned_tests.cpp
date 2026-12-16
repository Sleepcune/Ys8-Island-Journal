#include "material_core.h"
#include <algorithm>
#include <filesystem>
#include <iostream>
using namespace material;
namespace {
int passed=0,failed=0;
void check(bool value,const char* name){std::cout<<(value?"PASS ":"FAIL ")<<name<<"\n";(value?passed:failed)++;}
void put32(Bytes& b,std::size_t at,std::uint32_t value){for(unsigned n=0;n<4;n++)b[at+n]=static_cast<std::uint8_t>(value>>(8*n));}
void checksum(Bytes& b){std::uint32_t a=0,c=0;for(std::size_t i=0;i<b.size()-8;i+=4){std::uint32_t v=0;for(unsigned n=0;n<4;n++)v|=std::uint32_t(b[i+n])<<(8*n);a+=v;c+=~v;}put32(b,b.size()-8,a);put32(b,b.size()-4,c);}
Bytes fixture(){Bytes b(SaveSize);const int owned=Ids[8];b[0xb4ec+2*owned]=17;b[0xc0b4+owned/4]|=std::uint8_t(1u<<(2*(owned%4)));checksum(b);return b;}
Bytes zero_sentinels(){Bytes b(SaveSize);for(std::size_t i=0;i<b.size()-8;i++)b[i]=static_cast<std::uint8_t>(i*37+11);for(const int id:Ids){b[0xb4ec+2*id]=b[0xb4ec+2*id+1]=0;b[0xc0b4+id/4]&=static_cast<std::uint8_t>(~(1u<<(2*(id%4))));b[0xc0b4+id/4]|=0xaa;}checksum(b);return b;}
bool has_quantity(const Bytes& b,std::size_t index,int quantity,bool obtained){Rows parsed{};std::wstring error;return parse(b,parsed,error)&&parsed[index].quantity==quantity&&parsed[index].obtained==obtained;}
bool exact_changes(const Bytes& before,const Bytes& after,const Quantities& values){if(before.size()!=after.size())return false;Bytes expected=before;for(std::size_t n=0;n<Ids.size();n++){const int id=Ids[n];expected[0xb4ec+2*id]=static_cast<std::uint8_t>(values[n]);expected[0xb4ec+2*id+1]=static_cast<std::uint8_t>(values[n]>>8);if(values[n]>0)expected[0xc0b4+id/4]|=static_cast<std::uint8_t>(1u<<(2*(id%4)));}checksum(expected);return expected==after;}
}
int wmain(int argc,wchar_t** argv){
 if(argc!=2)return 2;
 const std::filesystem::path root=argv[1];std::filesystem::create_directories(root);
 const Bytes original=fixture();Bytes out,loaded;Rows rows{};std::wstring error,resolved;
 check(parse(original,rows,error)&&rows[0].quantity==0&&!rows[0].obtained,"synthetic unowned zero input is valid");
 Quantities values{};values[8]=17;
 check(edit_copy(original,values,out,error)&&out==original,"default zero and existing values preserve full input");
 check(has_quantity(out,0,0,false)&&has_quantity(out,8,17,true),"zero remains unowned while owned quantity stays unchanged");
 values[0]=1;bool changed=edit_copy(original,values,out,error);
 check(changed,"unowned zero can become one in an independent copy");
 check(changed&&has_quantity(out,0,1,true),"new one copy has valid checksum and obtained state");
 values[0]=999;changed=edit_copy(original,values,out,error);
 check(changed,"unowned zero can become 999 in an independent copy");
 check(changed&&has_quantity(out,0,999,true),"new 999 copy has valid checksum and obtained state");
 check(original==fixture(),"source bytes are unchanged by new-material attempts");
 values[0]=1000;check(!edit_copy(original,values,out,error),"1000 is rejected");
 values[0]=-1;check(!edit_copy(original,values,out,error),"negative quantity is rejected");
 values[0]=0;values[8]=42;
 check(edit_copy(original,values,out,error)&&has_quantity(out,8,42,true)&&has_quantity(out,0,0,false),"owned quantity changes without creating zero defaults");
 for(std::size_t i=0;i<Ids.size();++i)values[i]=edit_limit(i);
 changed=edit_copy(original,values,out,error);
 bool all=changed;for(std::size_t i=0;i<Ids.size()&&all;i++)all=has_quantity(out,i,values[i],true);
 check(all,"all items can be increased to their supported editing ceilings");
 const auto sentinels=zero_sentinels();
 for(std::size_t index=0;index<Ids.size();++index)for(const int desired:{0,1,edit_limit(index)}){
  values.fill(0);
  values[index]=desired;
  const bool ok=edit_copy(sentinels,values,out,error);
  check(ok&&exact_changes(sentinels,out,values)&&has_quantity(out,index,desired,desired>0),"each item supports zero, one, and its ceiling with exact isolated bytes and sentinel preservation");
 }
 for(std::size_t n=1;n<Ids.size();++n)if(Ids[n-1]/4==Ids[n]/4){
  values.fill(0);values[n-1]=1;values[n]=edit_limit(n);
  check(edit_copy(sentinels,values,out,error)&&exact_changes(sentinels,out,values),"shared obtained byte combines both target masks and preserves other bits");
 }
 auto consumed=sentinels;consumed[0xc0b4+Ids[0]/4]|=1u<<(2*(Ids[0]%4));checksum(consumed);values.fill(0);check(edit_copy(consumed,values,out,error)&&out==consumed,"consumed zero with obtained bit preserves every byte at default");values[0]=1;check(edit_copy(consumed,values,out,error)&&has_quantity(out,0,1,true)&&exact_changes(consumed,out,values),"consumed zero with obtained bit can be replenished");
 auto inconsistent=sentinels;inconsistent[0xb4ec+2*Ids[0]]=1;checksum(inconsistent);check(!parse(inconsistent,rows,error)&&!edit_copy(inconsistent,values,out,error)&&out.empty(),"positive quantity without obtained bit is rejected without output");
 const auto ingredient=std::find(Ids.begin(),Ids.end(),600);
 check(Ids.size()==130&&ingredient!=Ids.end()&&Ids[47]==628&&Ids[48]==530&&Ids[81]==550,"catalog includes ingredients, bait, fruit and meals");
 values.fill(0);values[81]=10;
 check(!edit_copy(sentinels,values,out,error)&&out.empty(),"food quantity over nine rejected");
 if(ingredient!=Ids.end()){
  const auto i=static_cast<std::size_t>(ingredient-Ids.begin());
  values.fill(0);values[i]=99;
  check(edit_copy(sentinels,values,out,error)&&exact_changes(sentinels,out,values),"99 ingredients change only their inventory and obtained fields");
  values[i]=100;
  check(!edit_copy(sentinels,values,out,error)&&out.empty(),"new quantity above the ingredient editing ceiling is rejected");
  auto unusual=sentinels;unusual[0xb4ec+2*600]=1;checksum(unusual);
  check(parse(unusual,rows,error)&&!rows[i].editable,"unexpected ingredient fields preserve compatibility with ordinary materials");
  values.fill(0);values[i]=1;values[0]=2;
  check(edit_copy(unusual,values,out,error)&&out[0xb4ec+2*600]==unusual[0xb4ec+2*600]&&out[0xc0b4+600/4]==unusual[0xc0b4+600/4],"editing ordinary materials preserves an unavailable ingredient");
  values[i]=2;
  check(!edit_copy(unusual,values,out,error)&&out.empty(),"unavailable ingredient cannot be changed");
  const auto bait=47;
  auto large=sentinels;large[0xb4ec+2*628]=141;large[0xc0b4+628/4]|=1;checksum(large);
  values.fill(0);values[bait]=141;
  check(Ids[bait]==628&&edit_copy(large,values,out,error)&&out==large,"preexisting bait stacks over 99 may be preserved exactly");
  values[bait]=140;
  check(edit_copy(large,values,out,error)&&has_quantity(out,bait,140,true),"larger native stacks can be reduced");
  values[bait]=142;
  check(!edit_copy(large,values,out,error)&&out.empty(),"larger native stacks cannot be increased beyond their observed original quantity");
 }
 values.fill(0);check(!edit_copy(original,values,out,error)&&out.empty(),"existing positive quantity cannot be reduced to zero");
 check(!output_is_allowed(L"Z:\\SteamLibrary\\steamapps\\common\\Ys VIII Lacrimosa of Dana\\unowned-never-create.dat",resolved,error),"game directory remains protected before file creation");
 check(!output_is_allowed(L"Z:\\SteamLibrary\\userdata\\unowned-never-create.dat",resolved,error),"Steam userdata remains protected before file creation");
 check(!output_is_allowed((root/L"save.dat:stream").wstring(),resolved,error),"alternate data stream remains rejected");
 const auto source=(root/L"synthetic-original.dat").wstring();
 check(write_new(source,original,error),"new synthetic source is created only inside private test directory");
 check(!write_new(source,original,error),"existing source path cannot be overwritten");
 check(load_file(source,loaded,error)&&loaded==original,"overwrite rejection preserves synthetic original exactly");
 const auto destination=(root/L"synthetic-existing-copy.dat").wstring();
 check(write_new(destination,original,error)&&!write_new(destination,original,error),"existing output remains CREATE_NEW only");
 check(load_file(destination,loaded,error)&&loaded==original,"existing destination remains unchanged");
 std::cout<<"SUMMARY passed="<<passed<<" failed="<<failed<<"\n";
 return failed?1:0;
}
