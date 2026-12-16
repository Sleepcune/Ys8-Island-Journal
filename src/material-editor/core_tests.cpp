#include "material_core.h"
#include <filesystem>
#include <iostream>
#include <fstream>
using namespace material;
namespace {
int passed=0,failed=0;
void check(bool b,const char* text){std::cout<<(b?"PASS ":"FAIL ")<<text<<"\n";(b?passed:failed)++;}
void word(Bytes& b,std::size_t at,std::uint32_t v){for(unsigned n=0;n<4;n++)b[at+n]=static_cast<std::uint8_t>(v>>(n*8));}
void checksum(Bytes& b){std::uint32_t a=0,c=0;for(std::size_t i=0;i<b.size()-8;i+=4){std::uint32_t v=0;for(unsigned n=0;n<4;n++)v|=std::uint32_t(b[i+n])<<(n*8);a+=v;c+=~v;}word(b,b.size()-8,a);word(b,b.size()-4,c);}
Bytes sample(){Bytes b(SaveSize);for(std::size_t i=0;i<b.size()-8;i++)b[i]=static_cast<std::uint8_t>(i*37);for(int id:Ids){b[0xb4ec+2*id]=17;b[0xb4ec+2*id+1]=0;b[0xc0b4+id/4]|=std::uint8_t(1u<<(2*(id%4)));}checksum(b);return b;}
}
int wmain(int argc,wchar_t** argv){
 if(argc!=2)return 2;
 std::filesystem::path root=argv[1];std::filesystem::create_directories(root);
 Bytes b=sample(),out;Rows rows{};std::wstring e,resolved;
 check(parse(b,rows,e),"valid fixed-format save accepted");
 check(rows[0].quantity==17&&rows[0].editable,"owned positive quantity enabled");
 auto bad=b;bad[1]^=1;check(!parse(bad,rows,e),"corrupt checksum rejected");
 bad.pop_back();check(!parse(bad,rows,e),"wrong length rejected");
 Quantities values{};values.fill(17);values[0]=999;
 check(edit_copy(b,values,out,e),"owned quantity can become 999");
 bool diff=out.size()==b.size();if(diff)for(std::size_t i=0;i<b.size();i++)if(out[i]!=b[i]&&!((i>=0xb744&&i<0xb746)||i>=b.size()-8))diff=false;
 check(diff&&out!=b,"only selected quantity and checksum change");
 check(parse(out,rows,e)&&rows[0].quantity==999,"edited copy has valid checksum");
 values[0]=0;check(!edit_copy(b,values,out,e),"zero rejected");values[0]=1000;check(!edit_copy(b,values,out,e),"over 999 rejected");values[0]=-1;check(!edit_copy(b,values,out,e),"negative rejected");
 bad=b;bad[0xb744]=0;bad[0xb745]=0;bad[0xc0b4+300/4]&=std::uint8_t(~(1u<<(2*(300%4))));checksum(bad);values[0]=1;
 check(edit_copy(bad,values,out,e)&&parse(out,rows,e)&&rows[0].quantity==1&&rows[0].obtained,"unowned material can be added with its obtained bit");
 bad=b;bad[0xc0b4+300/4]&=std::uint8_t(~(1u<<(2*(300%4))));checksum(bad);
 check(!parse(bad,rows,e)&&!edit_copy(bad,values,out,e)&&out.empty(),"positive count with no obtained flag is rejected without output");
 check(!output_is_allowed(L"Z:\\SteamLibrary\\steamapps\\common\\Ys VIII Lacrimosa of Dana\\never-create-test.dat",resolved,e),"game root output rejected before create");
 check(!output_is_allowed(L"Z:\\SteamLibrary\\userdata\\never-create-test.dat",resolved,e),"Steam userdata output rejected before create");
 check(!output_is_allowed((root/L"bad.dat:stream").wstring(),resolved,e),"alternate stream rejected");
 auto file=(root/L"core-created.dat").wstring();
 check(output_is_allowed(file,resolved,e),"private directory output accepted");
 values.fill(17);values[0]=999;edit_copy(b,values,out,e);
 check(write_new(file,out,e),"new private file written and verified");
 check(!write_new(file,out,e),"existing output never overwritten");
 Bytes loaded;check(load_file(file,loaded,e)&&loaded==out,"new file exact readback");
 check(!write_new(file,b,e)&&load_file(file,loaded,e)&&loaded==out,"refusing overwrite preserves existing bytes");
 check(!write_new((root/L"invalid.dat").wstring(),Bytes(3),e),"invalid output save rejected");
 std::cout<<"SUMMARY passed="<<passed<<" failed="<<failed<<"\n";return failed?1:0;
}
