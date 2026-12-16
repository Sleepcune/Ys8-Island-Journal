#include "material_core.h"
#include "../portable.h"
#include <algorithm>
#include <cwctype>
namespace material {
namespace {
struct Handle { HANDLE h=INVALID_HANDLE_VALUE;explicit Handle(HANDLE p):h(p){}~Handle(){if(h!=INVALID_HANDLE_VALUE)CloseHandle(h);}Handle(const Handle&)=delete;Handle& operator=(const Handle&)=delete;bool valid()const{return h!=INVALID_HANDLE_VALUE;} };
std::uint32_t u32(const Bytes& b,std::size_t at){return std::uint32_t(b[at])|(std::uint32_t(b[at+1])<<8)|(std::uint32_t(b[at+2])<<16)|(std::uint32_t(b[at+3])<<24);}
void put32(Bytes& b,std::size_t at,std::uint32_t v){for(unsigned n=0;n<4;n++)b[at+n]=static_cast<std::uint8_t>(v>>(n*8));}
std::array<std::uint32_t,2> sums(const Bytes& b){std::array<std::uint32_t,2> v{};for(std::size_t i=0;i<b.size()-8;i+=4){const auto w=u32(b,i);v[0]+=w;v[1]+=~w;}return v;}
std::wstring normalized(std::wstring p){if(p.rfind(L"\\\\?\\UNC\\",0)==0)p=L"\\\\"+p.substr(8);else if(p.rfind(L"\\\\?\\",0)==0)p=p.substr(4);std::replace(p.begin(),p.end(),L'/',L'\\');std::transform(p.begin(),p.end(),p.begin(),[](wchar_t c){return static_cast<wchar_t>(std::towlower(c));});while(p.size()>3&&p.back()==L'\\')p.pop_back();return p;}
bool under(const std::wstring& p,const std::wstring& root){return p==root||(p.size()>root.size()&&p.compare(0,root.size(),root)==0&&p[root.size()]==L'\\');}
bool protected_path(const std::wstring& p){
 const auto n=normalized(p)+L"\\";
 const auto root=ys8local::root();
 if(root.empty()||n.find(L"\\userdata\\")!=std::wstring::npos||n.find(L"\\steamapps\\common\\ys viii lacrimosa of dana\\")!=std::wstring::npos||n.find(L"\\savedata\\steamsave\\")!=std::wstring::npos)return true;
 return GetFileAttributesW((root/L"ys8.exe").c_str())!=INVALID_FILE_ATTRIBUTES && under(normalized(p),normalized(root.wstring()));
}
std::wstring final_path(HANDLE h){DWORD need=GetFinalPathNameByHandleW(h,nullptr,0,FILE_NAME_NORMALIZED|VOLUME_NAME_DOS);if(!need)return {};std::wstring p(need,L'\0');DWORD got=GetFinalPathNameByHandleW(h,p.data(),need,FILE_NAME_NORMALIZED|VOLUME_NAME_DOS);if(!got||got>=need)return {};p.resize(got);return p;}
bool split_path(const std::wstring& path,std::wstring& parent,std::wstring& name,std::wstring& e){
 if(path.empty()||path.find(L'\0')!=std::wstring::npos){e=L"输出文件名无效。";return false;}
 DWORD need=GetFullPathNameW(path.c_str(),0,nullptr,nullptr);if(!need){e=L"无法解析输出路径。";return false;}
 std::wstring full(need,L'\0');DWORD got=GetFullPathNameW(path.c_str(),need,full.data(),nullptr);if(!got||got>=need){e=L"无法解析输出路径。";return false;}full.resize(got);
 if(protected_path(full)){e=L"请另存到普通文件夹；禁止写入游戏目录或 Steam 云存档目录。";return false;}
 const auto at=full.find_last_of(L"\\/");if(at==std::wstring::npos||at+1>=full.size()){e=L"请提供新的文件名。";return false;}
 parent=full.substr(0,at==2?3:at);name=full.substr(at+1);
 if(name.empty()||name==L"."||name==L".."||name.find_first_of(L"<>:\"|?*")!=std::wstring::npos||name.back()==L'.'||name.back()==L' '){e=L"文件名含不允许的字符。";return false;}
 auto stem=normalized(name.substr(0,name.find(L'.')));if(stem==L"con"||stem==L"prn"||stem==L"aux"||stem==L"nul"||(stem.size()==4&&(stem.substr(0,3)==L"com"||stem.substr(0,3)==L"lpt")&&stem[3]>=L'1'&&stem[3]<=L'9')){e=L"不能使用系统保留文件名。";return false;}
 return true;
}
bool canonical_output(const std::wstring& path,std::wstring& resolved,std::wstring& e,HANDLE& directory){
 std::wstring parent,name;if(!split_path(path,parent,name,e))return false;
 directory=CreateFileW(parent.c_str(),FILE_READ_ATTRIBUTES,FILE_SHARE_READ|FILE_SHARE_WRITE,nullptr,OPEN_EXISTING,FILE_FLAG_BACKUP_SEMANTICS,nullptr);
 if(directory==INVALID_HANDLE_VALUE){e=L"输出文件夹不可用，请选择已存在的普通文件夹。";return false;}
 BY_HANDLE_FILE_INFORMATION info{};auto actual=final_path(directory);
 if(!GetFileInformationByHandle(directory,&info)||!(info.dwFileAttributes&FILE_ATTRIBUTE_DIRECTORY)||actual.empty()||protected_path(actual)){CloseHandle(directory);directory=INVALID_HANDLE_VALUE;e=L"输出文件夹解析后指向保护目录，已拒绝。";return false;}
 resolved=actual;if(resolved.back()!=L'\\')resolved+=L'\\';resolved+=name;
 if(protected_path(resolved)){CloseHandle(directory);directory=INVALID_HANDLE_VALUE;e=L"禁止输出到保护目录。";return false;}
 return true;
}
}
bool parse(const Bytes& b,Rows& rows,std::wstring& e){
 rows={};if(b.size()!=SaveSize){e=L"文件长度不符：仅支持 819200 字节的本版 SAVEDATA.DAT。";return false;}
 const auto cs=sums(b);if(u32(b,b.size()-8)!=cs[0]||u32(b,b.size()-4)!=cs[1]){e=L"存档校验不匹配，未进行编辑。";return false;}
 for(std::size_t n=0;n<Ids.size();++n){
  const int id=Ids[n];
  const auto at=std::size_t(0xb4ec+2*id);
  const int q=static_cast<std::int16_t>(std::uint16_t(b[at])|(std::uint16_t(b[at+1])<<8));
  const bool has=(b[0xc0b4+id/4]&(1u<<(2*(id%4))))!=0;
  const bool editable=q>=0&&q<=999&&(q==0||has);
  const bool original=n<OriginalItemCount;
  if(original&&!editable){
   e=q<0||q>999?L"普通素材数量超出已支持范围。":L"普通素材数量为正但缺少获得标记。";
   rows={};return false;
  }
  rows[n]={q,has,editable,edit_limit(n)};
 }
 e.clear();return true;
}
bool edit_copy(const Bytes& b,const Quantities& values,Bytes& out,std::wstring& e){
 out.clear();Rows rows{};if(!parse(b,rows,e))return false;
 for(std::size_t n=0;n<Ids.size();++n){
  const auto& row=rows[n];
  if(valid_quantity(row,values[n]))continue;
  e=Names[n];
  if(!row.editable)e+=L"的存档记录不符合预期，已保留原值。";
  else e+=L"的数量需填写 "+std::to_wstring(row.quantity==0?0:1)+L"–"+std::to_wstring(maximum_quantity(row))+L"。";
  return false;
 }
 out=b;for(std::size_t n=0;n<Ids.size();n++){if(values[n]==rows[n].quantity)continue;const int id=Ids[n];const auto at=std::size_t(0xb4ec+2*id);out[at]=static_cast<std::uint8_t>(values[n]);out[at+1]=static_cast<std::uint8_t>(values[n]>>8);if(rows[n].quantity==0&&values[n]>0)out[0xc0b4+id/4]|=static_cast<std::uint8_t>(1u<<(2*(id%4)));}
 const auto cs=sums(out);put32(out,out.size()-8,cs[0]);put32(out,out.size()-4,cs[1]);return true;
}
bool load_file(const std::wstring& path,Bytes& out,std::wstring& e){
 out.clear();Handle h(CreateFileW(path.c_str(),GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL,nullptr));if(!h.valid()){e=L"无法只读打开源文件；请确认文件存在且未被写入占用。";return false;}
 LARGE_INTEGER size{};if(!GetFileSizeEx(h.h,&size)||size.QuadPart!=static_cast<LONGLONG>(SaveSize)){e=L"文件长度不符：仅支持 819200 字节存档。";return false;}
 Bytes b(SaveSize);DWORD got=0;if(!ReadFile(h.h,b.data(),static_cast<DWORD>(b.size()),&got,nullptr)||got!=b.size()){e=L"读取源文件失败。";return false;}Rows rows{};if(!parse(b,rows,e))return false;out=std::move(b);return true;
}
bool output_is_allowed(const std::wstring& path,std::wstring& resolved,std::wstring& e){HANDLE d=INVALID_HANDLE_VALUE;const bool ok=canonical_output(path,resolved,e,d);if(d!=INVALID_HANDLE_VALUE)CloseHandle(d);return ok;}
bool write_new(const std::wstring& path,const Bytes& b,std::wstring& e){
 Rows rows{};if(!parse(b,rows,e))return false;
 HANDLE directory=INVALID_HANDLE_VALUE;std::wstring resolved;if(!canonical_output(path,resolved,e,directory))return false;Handle hold(directory);
 Handle h(CreateFileW(resolved.c_str(),GENERIC_WRITE|GENERIC_READ|DELETE,FILE_SHARE_READ,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL|FILE_FLAG_OPEN_REPARSE_POINT,nullptr));if(!h.valid()){e=GetLastError()==ERROR_FILE_EXISTS||GetLastError()==ERROR_ALREADY_EXISTS?L"目标文件已存在，绝不覆盖。请换一个新文件名。":L"无法新建副本，请检查路径和写入权限。";return false;}
 const auto cleanup=[&](){FILE_DISPOSITION_INFO disposition{};disposition.DeleteFile=TRUE;return SetFileInformationByHandle(h.h,FileDispositionInfo,&disposition,sizeof disposition)!=0;};
 DWORD written=0;bool ok=WriteFile(h.h,b.data(),static_cast<DWORD>(b.size()),&written,nullptr)&&written==b.size()&&FlushFileBuffers(h.h);
 if(ok){LARGE_INTEGER start{};ok=SetFilePointerEx(h.h,start,nullptr,FILE_BEGIN)!=0;Bytes again(b.size());DWORD got=0;if(ok)ok=ReadFile(h.h,again.data(),static_cast<DWORD>(again.size()),&got,nullptr)&&got==again.size()&&again==b;if(ok)ok=parse(again,rows,e);}
 if(!ok){const bool removed=cleanup();e=removed?L"副本写入或读回校验失败，新建的失败文件已撤回。":L"副本写入失败，无法自动撤回新文件；源文件未更改，请检查输出位置。";return false;}
 e.clear();return true;
}
}
