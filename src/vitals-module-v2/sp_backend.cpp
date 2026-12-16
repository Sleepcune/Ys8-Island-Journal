#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include "../portable.h"
#include <tlhelp32.h>
#include <bcrypt.h>
#include "sp_backend.h"
#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <cstring>
#include <cwctype>
#include <mutex>
#include <sstream>
#include <iomanip>
#include <stdexcept>
#include <thread>
#include <new>

namespace ys8spdetail {
namespace {
using Bytes=std::vector<unsigned char>;
constexpr std::array<unsigned char,14> original={0x01,0x99,0x58,0x0e,0x02,0,0x0f,0x89,0x0f,0x05,0,0,0x33,0xed};
constexpr std::size_t page_size=4096, stub_offset=128;
constexpr DWORD version=2, heartbeat_limit=240;
constexpr char magic[8]={'Y','S','8','S','P','V','2',0};
const wchar_t* game_path=ys8local::executable();
const char* game_hash="9dc6d0e5eef4eeba6f776f2ddef9713f4da8cd2ff65f7ce77a6b25b702f32e65";
struct Failure:std::runtime_error {std::string code;Failure(std::string c,std::string m):runtime_error(std::move(m)),code(std::move(c)){} };
[[noreturn]] void fail(const char* code,const std::string& message) {throw Failure(code,message);}
void require(bool ok,const char* code,const char* message) {if(!ok)fail(code,std::string(message)+" (Win32="+std::to_string(GetLastError())+")");}
Result success(){return {true,"ok","ok"};}
Result failure(const Failure& e){return {false,e.code,e.what()};}
struct Handle {
    HANDLE h=nullptr;
    Handle()=default;explicit Handle(HANDLE x):h(x){}
    ~Handle(){if(h&&h!=INVALID_HANDLE_VALUE)CloseHandle(h);}
    Handle(const Handle&)=delete;Handle& operator=(const Handle&)=delete;
    Handle(Handle&& x)noexcept:h(x.h){x.h=nullptr;}
    Handle& operator=(Handle&& x)noexcept{if(this!=&x){if(h&&h!=INVALID_HANDLE_VALUE)CloseHandle(h);h=x.h;x.h=nullptr;}return *this;}
    explicit operator bool()const{return h&&h!=INVALID_HANDLE_VALUE;}
};
std::uint64_t creation(HANDLE process) {FILETIME a{},b{},c{},d{};require(GetProcessTimes(process,&a,&b,&c,&d),"process_time","Cannot read process identity");return (std::uint64_t(a.dwHighDateTime)<<32)|a.dwLowDateTime;}
std::wstring canonical(const std::wstring& path) {
    Handle f(CreateFileW(path.c_str(),FILE_READ_ATTRIBUTES,FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,nullptr,OPEN_EXISTING,0,nullptr));
    require(bool(f),"path","Cannot open executable path");
    std::wstring out(32768,L'\0');DWORD n=GetFinalPathNameByHandleW(f.h,out.data(),DWORD(out.size()),FILE_NAME_NORMALIZED|VOLUME_NAME_DOS);
    require(n>0&&n<out.size(),"path","Cannot resolve executable path");out.resize(n);
    if(out.rfind(L"\\\\?\\",0)==0)out.erase(0,4);
    std::transform(out.begin(),out.end(),out.begin(),[](wchar_t c){return std::towlower(c);});return out;
}
Bytes file_bytes(const std::wstring& path) {
    Handle f(CreateFileW(path.c_str(),GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL,nullptr));
    require(bool(f),"file","Cannot read executable");LARGE_INTEGER size{};require(GetFileSizeEx(f.h,&size)&&size.QuadPart>0&&size.QuadPart<=128*1024*1024,"file_size","Executable file size is unsupported");
    Bytes out(static_cast<std::size_t>(size.QuadPart));DWORD n=0;require(ReadFile(f.h,out.data(),DWORD(out.size()),&n,nullptr)&&n==out.size(),"file_read","Cannot read entire executable");return out;
}
std::string sha256(const Bytes& data) {
    BCRYPT_ALG_HANDLE alg=nullptr;BCRYPT_HASH_HANDLE hash=nullptr;
    require(BCryptOpenAlgorithmProvider(&alg,BCRYPT_SHA256_ALGORITHM,nullptr,0)>=0,"hash","SHA256 provider unavailable");
    DWORD object_size=0,n=0;NTSTATUS s=BCryptGetProperty(alg,BCRYPT_OBJECT_LENGTH,reinterpret_cast<PUCHAR>(&object_size),4,&n,0);
    Bytes storage(object_size),digest(32);
    if(s>=0)s=BCryptCreateHash(alg,&hash,storage.data(),DWORD(storage.size()),nullptr,0,0);
    if(s>=0)s=BCryptHashData(hash,const_cast<PUCHAR>(data.data()),ULONG(data.size()),0);
    if(s>=0)s=BCryptFinishHash(hash,digest.data(),ULONG(digest.size()),0);
    if(hash){BCryptDestroyHash(hash);}BCryptCloseAlgorithmProvider(alg,0);
    require(s>=0,"hash","SHA256 computation failed");std::ostringstream text;text<<std::hex<<std::setfill('0');for(auto b:digest)text<<std::setw(2)<<unsigned(b);return text.str();
}
struct Image {
    Bytes bytes;IMAGE_NT_HEADERS64 nt{};std::vector<IMAGE_SECTION_HEADER> sections;
    explicit Image(const std::wstring& path):bytes(file_bytes(path)) {
        require(bytes.size()>=sizeof(IMAGE_DOS_HEADER),"pe","Truncated DOS header");IMAGE_DOS_HEADER dos{};std::memcpy(&dos,bytes.data(),sizeof dos);
        require(dos.e_magic==IMAGE_DOS_SIGNATURE&&dos.e_lfanew>0&&std::size_t(dos.e_lfanew)+sizeof nt<=bytes.size(),"pe","Invalid PE header");
        std::memcpy(&nt,bytes.data()+dos.e_lfanew,sizeof nt);
        require(nt.Signature==IMAGE_NT_SIGNATURE&&nt.FileHeader.Machine==IMAGE_FILE_MACHINE_AMD64&&nt.OptionalHeader.Magic==IMAGE_NT_OPTIONAL_HDR64_MAGIC,"architecture","Only native AMD64 PE images are supported");
        auto start=std::size_t(dos.e_lfanew)+4+sizeof(IMAGE_FILE_HEADER)+nt.FileHeader.SizeOfOptionalHeader;
        require(nt.FileHeader.NumberOfSections<128&&start+nt.FileHeader.NumberOfSections*sizeof(IMAGE_SECTION_HEADER)<=bytes.size(),"pe","Invalid PE sections");
        sections.resize(nt.FileHeader.NumberOfSections);std::memcpy(sections.data(),bytes.data()+start,sections.size()*sizeof(IMAGE_SECTION_HEADER));
    }
    Bytes at(DWORD rva,DWORD size)const {
        for(const auto& s:sections)if(rva>=s.VirtualAddress&&std::uint64_t(rva)+size<=std::uint64_t(s.VirtualAddress)+s.SizeOfRawData) {
            auto off=std::uint64_t(s.PointerToRawData)+rva-s.VirtualAddress;
            require(off+size<=bytes.size(),"pe","RVA exceeds file");return Bytes(bytes.begin()+off,bytes.begin()+off+size);
        }
        fail("pe","RVA is not mapped by file-backed section");
    }
    unsigned signature_count()const {
        unsigned count=0;for(const auto& s:sections)if(s.Characteristics&IMAGE_SCN_MEM_EXECUTE) {
            auto end=std::min<std::uint64_t>(bytes.size(),std::uint64_t(s.PointerToRawData)+s.SizeOfRawData);
            for(auto at=std::uint64_t(s.PointerToRawData);at+original.size()<=end;++at)if(std::equal(original.begin(),original.end(),bytes.begin()+at))++count;
        }return count;
    }
};
void read(HANDLE p,std::uint64_t at,void* out,std::size_t size) {SIZE_T done=0;require(ReadProcessMemory(p,reinterpret_cast<LPCVOID>(at),out,size,&done)&&done==size,"read","Remote read failed");}
void write(HANDLE p,std::uint64_t at,const void* in,std::size_t size) {SIZE_T done=0;require(WriteProcessMemory(p,reinterpret_cast<LPVOID>(at),in,size,&done)&&done==size,"write","Remote write failed");}
Bytes read_bytes(HANDLE p,std::uint64_t at,std::size_t size){Bytes b(size);read(p,at,b.data(),b.size());return b;}
struct Profile {std::wstring path;FileIdentity identity;DWORD hook_rva=0,context_rva=0,context_size=0,manager_global_rva=0,engine_global_rva=0,function_rva=0,outgoing_return_rva=0,branch_rva=0;bool passive=false;};
struct RemoteState {
    char marker[8];DWORD format,size,target_pid,owner_pid;
    std::uint64_t target_start,owner_start,module,hook,code,data;
    DWORD original_protect;float factor;
    LONG missed;DWORD threshold;
    std::uint64_t executions,engine;
    float raw,scaled;DWORD fallback;LONG sequence;
    char file_hash[65];unsigned char saved[19]; DWORD settings; std::uint64_t manager_global,engine_global,function,image_size;DWORD heartbeat_sequence,heartbeat_low,heartbeat_high,reserved;std::uint64_t bound_manager,bound_engine,bound_leader,outgoing_return,branch_target;
};
struct CodeHeader {char marker[8];DWORD format,size;std::uint64_t state,hook,target_start;DWORD target_pid,reserved;char file_hash[65];};
static_assert(sizeof(CodeHeader)<=stub_offset);
void u64(Bytes& b,std::uint64_t n){for(int i=0;i<8;++i)b.push_back(static_cast<unsigned char>(n>>(8*i)));}
void absolute_jump(Bytes& b,std::uint64_t target){b.insert(b.end(),{0xff,0x25,0,0,0,0});u64(b,target);}
Bytes patch(std::uint64_t code){Bytes b;absolute_jump(b,code+stub_offset);while(b.size()<original.size())b.push_back(0x90);return b;}
extern "C" unsigned char vitals_sp_stub_begin[],vitals_sp_stub_end[],vitals_sp_stub_state[],vitals_sp_stub_resume[],vitals_sp_stub_branch[];
static_assert(offsetof(RemoteState,executions)==88 && offsetof(RemoteState,missed)==80 && offsetof(RemoteState,settings)==204);
static_assert(offsetof(RemoteState,manager_global)==208 && offsetof(RemoteState,engine_global)==216 && offsetof(RemoteState,function)==224 && offsetof(RemoteState,image_size)==232 && offsetof(RemoteState,module)==40);
static_assert(offsetof(RemoteState,heartbeat_sequence)==240 && offsetof(RemoteState,heartbeat_low)==244 && offsetof(RemoteState,heartbeat_high)==248);
static_assert(offsetof(RemoteState,bound_manager)==256 && offsetof(RemoteState,bound_engine)==264 && offsetof(RemoteState,bound_leader)==272 && offsetof(RemoteState,outgoing_return)==280 && offsetof(RemoteState,branch_target)==288);
Bytes code_page(const RemoteState& s) {
    Bytes b(page_size,0xcc);CodeHeader h{};std::memcpy(h.marker,magic,8);h.format=version;h.size=sizeof h;h.state=s.data;h.hook=s.hook;h.target_start=s.target_start;h.target_pid=s.target_pid;std::memcpy(h.file_hash,s.file_hash,65);std::memcpy(b.data(),&h,sizeof h);
    const auto count=static_cast<std::size_t>(vitals_sp_stub_end-vitals_sp_stub_begin);
    require(stub_offset+count<page_size,"stub","SP stub exceeds its page");
    std::copy(vitals_sp_stub_begin,vitals_sp_stub_end,b.begin()+stub_offset);
    const auto state_offset=stub_offset+(vitals_sp_stub_state-vitals_sp_stub_begin);
    const auto resume_offset=stub_offset+(vitals_sp_stub_resume-vitals_sp_stub_begin);
    const auto branch_offset=stub_offset+(vitals_sp_stub_branch-vitals_sp_stub_begin);std::memcpy(b.data()+branch_offset,&s.branch_target,8);
    auto resume=s.hook+original.size();std::memcpy(b.data()+state_offset,&s.data,8);std::memcpy(b.data()+resume_offset,&resume,8);return b;
}

bool alive(HANDLE p){return p&&WaitForSingleObject(p,0)==WAIT_TIMEOUT;}
bool owner_alive(DWORD pid,std::uint64_t start) {
    Handle p(OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION|SYNCHRONIZE,FALSE,pid));
    if(!p)return GetLastError()==ERROR_ACCESS_DENIED;
    return alive(p.h)&&creation(p.h)==start;
}
struct ThreadGroup {
    struct Entry {Handle handle;DWORD id;bool suspended=false;};std::vector<Entry>& entries;
    std::uint64_t& suspends;std::uint64_t& resumes;int& injected_failures;bool resumed=false;
    ThreadGroup(std::vector<Entry>& pending,std::uint64_t& s,std::uint64_t& r,int& failures):entries(pending),suspends(s),resumes(r),injected_failures(failures){}
    bool resume()noexcept {
        bool ok=true;for(auto it=entries.rbegin();it!=entries.rend();++it)if(it->handle&&it->suspended) {
            DWORD v=DWORD(-1);
            if(injected_failures!=0){if(injected_failures>0)--injected_failures;SetLastError(ERROR_ACCESS_DENIED);}
            else v=ResumeThread(it->handle.h);
            if(v==DWORD(-1)){DWORD exit_code=STILL_ACTIVE;if(GetExitCodeThread(it->handle.h,&exit_code)&&exit_code!=STILL_ACTIVE){it->suspended=false;}else ok=false;}
            else{++resumes;it->suspended=false;}
        }
        resumed=ok;if(resumed)entries.clear();return ok;
    }
    ~ThreadGroup(){if(!resumed)resume();}
    void freeze(DWORD pid) {
        for(int round=0;round<3;++round) {
            Handle snapshot(CreateToolhelp32Snapshot(TH32CS_SNAPTHREAD,0));require(bool(snapshot),"threads","Cannot snapshot threads");
            THREADENTRY32 e{};e.dwSize=sizeof e;bool added=false;
            if(Thread32First(snapshot.h,&e))do {if(e.th32OwnerProcessID!=pid)continue;
                if(std::any_of(entries.begin(),entries.end(),[&](const auto& x){return x.id==e.th32ThreadID;}))continue;
                Handle t(OpenThread(THREAD_SUSPEND_RESUME|THREAD_GET_CONTEXT|THREAD_QUERY_INFORMATION,FALSE,e.th32ThreadID));
                require(bool(t),"thread_open","Cannot open target thread");
                entries.push_back({std::move(t),e.th32ThreadID,false});
                require(SuspendThread(entries.back().handle.h)!=DWORD(-1),"thread_suspend","Cannot suspend target thread");++suspends;
                entries.back().suspended=true;added=true;
            }while(Thread32Next(snapshot.h,&e));
            if(!added){require(!entries.empty(),"threads","Target has no suspended threads");return;}
        }
        fail("thread_churn","Thread set did not stabilize");
    }
    bool instruction_outside(std::uint64_t begin,std::uint64_t length) {
        for(auto& e:entries){CONTEXT c{};c.ContextFlags=CONTEXT_CONTROL;require(GetThreadContext(e.handle.h,&c),"thread_context","Cannot read suspended instruction pointer");if(c.Rip>=begin&&c.Rip<begin+length)return false;}return true;
    }
};
}

Result inspect_file(const std::wstring& path,FileIdentity& out) {
    try{Image i(path);out={i.bytes.size(),i.nt.FileHeader.Machine,sha256(i.bytes)};return success();}catch(const Failure& e){return failure(e);}
}
std::vector<std::uint32_t> enumerate_supported_processes() {
    std::vector<std::uint32_t> out;Handle snap(CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS,0));if(!snap)return out;
    PROCESSENTRY32W e{};e.dwSize=sizeof e;if(Process32FirstW(snap.h,&e))do {if(_wcsicmp(e.szExeFile,L"ys8.exe")==0)out.push_back(e.th32ProcessID);}while(Process32NextW(snap.h,&e));return out;
}
struct Session::Impl {
    Impl* retained_next=nullptr;
    Handle process,exclusive,stop,owner_thread_handle;bool owns_mutex=false,installed=false,retained=false,allocated_here=false,destructor_exception=false;DWORD pid=0,thread_owner=0;
    std::uint64_t target_start=0,module=0,code=0,data=0,code_identity=0,data_identity=0,suspends=0,resumes=0,image_size=0;
    std::vector<ThreadGroup::Entry> pending_threads;int injected_resume_failures=0,injected_protection_failures=0;DWORD pending_hook_protect=0;
    Bytes expected_context,our_patch;Profile profile;RemoteState remote{};
    std::thread heartbeat;std::mutex mutex;std::string last_error;int fault=0;
    static std::uint64_t interrupt_time(){auto* p=reinterpret_cast<volatile DWORD*>(0x7ffe0008);for(int attempt=0;attempt<3;++attempt){DWORD high=p[1],low=p[0];if(high==p[2])return(std::uint64_t(high)<<32)|low;}return 0;}
    bool on_owner_thread()const{return GetCurrentThreadId()==thread_owner&&owner_thread_handle&&WaitForSingleObject(owner_thread_handle.h,0)==WAIT_TIMEOUT;}
    Status status();Result detach();
#ifdef YS8_VITALS_TESTING
    void inject_fault(int stage){if(stage==4)stop_heartbeat();else if(stage==5)injected_resume_failures=2;else if(stage==6)fault=6;else if(stage==8)injected_resume_failures=-1;else if(stage==7)injected_protection_failures=-1;else{fault=stage;if(stage==0){injected_resume_failures=0;injected_protection_failures=0;}}}
#endif
    bool target_alive()const{return alive(process.h);}
    void stop_heartbeat(){if(stop)SetEvent(stop.h);if(heartbeat.joinable())heartbeat.join();stop=Handle();}
    void begin_heartbeat(){stop=Handle(CreateEventW(nullptr,TRUE,FALSE,nullptr));require(bool(stop),"heartbeat","Cannot create heartbeat event");
        try {heartbeat=std::thread([this]{
            LONG zero=0;DWORD seq=2;while(WaitForSingleObject(stop.h,100)==WAIT_TIMEOUT) {
                unsigned char current[14]{};SIZE_T done=0;
                if(!ReadProcessMemory(process.h,reinterpret_cast<LPCVOID>(module+profile.hook_rva),current,sizeof current,&done)||done!=sizeof current||!std::equal(our_patch.begin(),our_patch.end(),current))break;
                if(!WriteProcessMemory(process.h,reinterpret_cast<LPVOID>(data+offsetof(RemoteState,missed)),&zero,sizeof zero,&done)||done!=sizeof zero)break;
                // Keep the shared SP full even when the game reaches it from
                // a native write path outside the narrow negative-delta hook.
                // This is a small read/write maintenance pass and does not
                // suspend the game threads.
                DWORD settings=0;std::uint64_t bound_manager=0,bound_engine=0,manager_global=0,engine_global=0;
                if(!ReadProcessMemory(process.h,reinterpret_cast<LPCVOID>(data+offsetof(RemoteState,settings)),&settings,4,&done)||done!=4)break;
                if(settings==0x20){
                    if(!ReadProcessMemory(process.h,reinterpret_cast<LPCVOID>(data+offsetof(RemoteState,bound_manager)),&bound_manager,8,&done)||done!=8)break;
                    if(!ReadProcessMemory(process.h,reinterpret_cast<LPCVOID>(data+offsetof(RemoteState,bound_engine)),&bound_engine,8,&done)||done!=8)break;
                    if(!ReadProcessMemory(process.h,reinterpret_cast<LPCVOID>(module+profile.manager_global_rva),&manager_global,8,&done)||done!=8)break;
                    if(!ReadProcessMemory(process.h,reinterpret_cast<LPCVOID>(module+profile.engine_global_rva),&engine_global,8,&done)||done!=8)break;
                    if(manager_global==bound_manager&&engine_global==bound_engine&&bound_manager&&bound_engine){
                        std::int32_t source=0,current=0; if(!ReadProcessMemory(process.h,reinterpret_cast<LPCVOID>(bound_engine+0x2c711c),&source,4,&done)||done!=4)break;
                        const auto clamped=std::max<std::int32_t>(100,std::min<std::int32_t>(200,source));const std::int32_t maximum=clamped*100;
                        if(!ReadProcessMemory(process.h,reinterpret_cast<LPCVOID>(bound_manager+0x20e58),&current,4,&done)||done!=4)break;
                        if(current<maximum&&!WriteProcessMemory(process.h,reinterpret_cast<LPVOID>(bound_manager+0x20e58),&maximum,4,&done))break;
                    }
                }
                DWORD odd=seq+1,even=seq+2;auto time=interrupt_time();if(!time)break;
                if(!WriteProcessMemory(process.h,reinterpret_cast<LPVOID>(data+offsetof(RemoteState,heartbeat_sequence)),&odd,4,&done)||done!=4)break;
                if(!WriteProcessMemory(process.h,reinterpret_cast<LPVOID>(data+offsetof(RemoteState,heartbeat_low)),&time,8,&done)||done!=8)break;
                if(!WriteProcessMemory(process.h,reinterpret_cast<LPVOID>(data+offsetof(RemoteState,heartbeat_sequence)),&even,4,&done)||done!=4)break;
                seq=even;
            }
        });}catch(const std::exception& e){fail("heartbeat_start",e.what());}
    }
    std::size_t pending_suspend_count()const{return static_cast<std::size_t>(std::count_if(pending_threads.begin(),pending_threads.end(),[](const auto& e){return e.suspended;}));}
    bool retry_pending_threads(){if(pending_threads.empty())return true;ThreadGroup retry(pending_threads,suspends,resumes,injected_resume_failures);return retry.resume();}
    void release_local(){stop_heartbeat();if(retained||!pending_threads.empty()||pending_hook_protect||code||data)return;if(owns_mutex){ReleaseMutex(exclusive.h);owns_mutex=false;}exclusive=Handle();process=Handle();installed=false;pid=0;code_identity=data_identity=0;}
    void validate_context(bool hooked){auto bytes=read_bytes(process.h,module+profile.context_rva,profile.context_size);auto offset=profile.hook_rva-profile.context_rva;
        if(hooked)std::copy(original.begin(),original.end(),bytes.begin()+offset);
        require(bytes==expected_context,"context_mismatch","Loaded timing context differs from supported file");}
    void load_remote() {read(process.h,data,&remote,sizeof remote);}
    void neutralize(){DWORD settings=0;write(process.h,data+offsetof(RemoteState,settings),&settings,4);float one=1,check=0;LONG zero=0;write(process.h,data+offsetof(RemoteState,factor),&one,4);read(process.h,data+offsetof(RemoteState,factor),&check,4);require(check==1.f,"readback","Neutral factor read-back differs");write(process.h,data+offsetof(RemoteState,missed),&zero,4);}
    void protection(std::uint64_t at,DWORD expected){MEMORY_BASIC_INFORMATION m{};require(VirtualQueryEx(process.h,reinterpret_cast<LPCVOID>(at),&m,sizeof m)==sizeof m&&m.State==MEM_COMMIT&&m.Protect==expected,"protection","Remote allocation protection differs");}
    void verify_owned() {
        require(read_bytes(process.h,module+profile.hook_rva,14)==our_patch,"foreign_hook","Hook no longer belongs to this backend");
        load_remote();require(std::memcmp(remote.marker,magic,8)==0&&remote.format==version&&remote.size==sizeof remote&&remote.target_pid==pid&&remote.target_start==target_start&&remote.hook==module+profile.hook_rva&&remote.module==module&&remote.code==code&&remote.data==data&&remote.threshold==heartbeat_limit&&std::memcmp(remote.saved,original.data(),14)==0&&std::string(remote.file_hash,64)==profile.identity.sha256,"ownership","Unrecognized hook metadata");
        require(remote.manager_global==module+profile.manager_global_rva&&remote.engine_global==module+profile.engine_global_rva&&remote.function==module+profile.function_rva&&remote.image_size==image_size,"ownership","HP immutable world metadata differs");
        require(remote.outgoing_return==module+profile.outgoing_return_rva&&remote.branch_target==module+profile.branch_rva,"ownership","Native continuation metadata differs");
        require(read_bytes(process.h,code,page_size)==code_page(remote),"foreign_stub","Owned code page differs from expected stub");protection(code,PAGE_EXECUTE_READ);protection(data,PAGE_READWRITE);validate_context(true);
    }
    void verify_cleanup_resources(){
        require(read_bytes(process.h,module+profile.hook_rva,original.size())==Bytes(original.begin(),original.end()),"foreign_hook","Hook bytes changed after detach; retained allocations will not be freed");
        validate_context(false);
        if(data){
            RemoteState current{};read(process.h,data,&current,sizeof current);
            require(std::memcmp(current.marker,magic,8)==0&&current.format==version&&current.size==sizeof current&&current.target_pid==pid&&current.target_start==target_start&&current.module==module&&current.hook==module+profile.hook_rva&&current.data==data_identity&&current.code==code_identity&&std::string(current.file_hash,64)==profile.identity.sha256,"ownership","Retained parameter page identity differs");
            remote=current;protection(data,PAGE_READWRITE);
        }
        if(code){require(read_bytes(process.h,code,page_size)==code_page(remote),"foreign_stub","Retained code page identity differs");protection(code,PAGE_EXECUTE_READ);}
    }
    bool free_owned_allocations(){
        auto release=[&](std::uint64_t& address){
            if(!address)return true;
            if(fault==6){fault=0;SetLastError(ERROR_ACCESS_DENIED);return false;}
            if(!VirtualFreeEx(process.h,reinterpret_cast<LPVOID>(address),0,MEM_RELEASE))return false;
            address=0;return true;
        };
        bool code_freed=release(code);bool data_freed=release(data);
        retained=!(code_freed&&data_freed)||pending_suspend_count()!=0||pending_hook_protect!=0;
        return !retained;
    }
    bool restore_hook_protection(){
        if(!pending_hook_protect)return true;
        if(injected_protection_failures!=0){if(injected_protection_failures>0)--injected_protection_failures;SetLastError(ERROR_ACCESS_DENIED);return false;}
        DWORD ignored=0;if(!VirtualProtectEx(process.h,reinterpret_cast<LPVOID>(module+profile.hook_rva),original.size(),pending_hook_protect,&ignored))return false;
        pending_hook_protect=0;return true;
    }
    void mutate_patch(const Bytes& from,const Bytes& to,bool removing) {
        require(retry_pending_threads(),"thread_resume","Outstanding target-thread suspend debt could not be cleared");
        for(int attempt=0;attempt<30;++attempt){ThreadGroup threads(pending_threads,suspends,resumes,injected_resume_failures);threads.freeze(pid);
            if(!threads.instruction_outside(module+profile.hook_rva,14)||(removing&&!threads.instruction_outside(code,page_size))) {require(threads.resume(),"thread_resume","Cannot resume a suspended target thread");Sleep(1);continue;}
            require(read_bytes(process.h,module+profile.hook_rva,14)==from,"foreign_hook","Patch bytes changed before protected mutation");
            validate_context(removing);
            if(fault==1){fault=0;fail("test_fault","Injected failure after real thread suspension");}
            DWORD old=0;require(VirtualProtectEx(process.h,reinterpret_cast<LPVOID>(module+profile.hook_rva),14,PAGE_EXECUTE_READWRITE,&old),"protect","Cannot temporarily unlock hook page");
            pending_hook_protect=old;bool protection_restored=false;
            try {
                write(process.h,module+profile.hook_rva,to.data(),to.size());
                require(read_bytes(process.h,module+profile.hook_rva,to.size())==to,"readback","Patch read-back differs");
                if(fault==2){fault=0;fail("test_fault","Injected failure after real patch publication");}
                require(FlushInstructionCache(process.h,reinterpret_cast<LPCVOID>(module+profile.hook_rva),14),"flush","Cannot flush hook instruction cache");
                require(restore_hook_protection(),"protect_restore","Cannot restore hook page protection");protection_restored=true;
            } catch(...) {
                bool restored=false;try{write(process.h,module+profile.hook_rva,from.data(),from.size());restored=read_bytes(process.h,module+profile.hook_rva,from.size())==from;FlushInstructionCache(process.h,reinterpret_cast<LPCVOID>(module+profile.hook_rva),14);}catch(...){}
                bool rollback_protect=protection_restored||restore_hook_protection();
                if(!restored){retained=true;installed=true;}
                if(!rollback_protect){retained=true;fail("rollback_protection","Timing bytes rollback attempted, but restoring original page protection failed");}throw;
            }
            // Publication is committed before resuming: failure must never free a live jump target.
            installed=!removing;
            if(fault==3){fault=0;retained=!removing;fail("test_fault","Injected failure after commit before thread resume");}
            require(threads.resume(),"thread_resume","Cannot resume a suspended target thread");return;
        }
        fail("busy_instruction","Thread instruction pointer remained inside the protected patch/stub region; no unsafe mutation performed");
    }
    static std::uint64_t checked_address(std::uint64_t base,std::uint64_t offset,std::size_t size){constexpr std::uint64_t user_limit=0x00007fffffff0000ULL;require(base>=0x10000&&base<user_limit&&offset<user_limit-base&&size<=user_limit-base-offset,"unreadable_world","SP field address is outside the admitted user range");return base+offset;}
    template<class T>T member(std::uint64_t base,std::uint64_t offset=0){const auto at=checked_address(base,offset,sizeof(T));T out{};MEMORY_BASIC_INFORMATION m{};require(VirtualQueryEx(process.h,reinterpret_cast<LPCVOID>(at),&m,sizeof m)==sizeof m&&m.State==MEM_COMMIT&&!(m.Protect&(PAGE_NOACCESS|PAGE_GUARD))&&at>=reinterpret_cast<std::uint64_t>(m.BaseAddress)&&sizeof(T)<=m.RegionSize-(at-reinterpret_cast<std::uint64_t>(m.BaseAddress)),"unreadable_world","SP field is not fully committed/readable");read(process.h,at,&out,sizeof out);return out;}
    State snapshot(){
        State s;s.manager=member<std::uint64_t>(module,profile.manager_global_rva);require(s.manager!=0,"world_unavailable","Manager is null");
        s.engine=member<std::uint64_t>(s.manager,0x1e00);require(s.engine&&s.engine==member<std::uint64_t>(module,profile.engine_global_rva),"world_unavailable","Engine roots differ");
        s.leader=member<std::uint64_t>(s.engine,0x2e61f8);require(s.leader!=0,"world_unavailable","Current leader is null");
        int hits=0;for(int i=0;i<20;++i)if(member<std::uint64_t>(s.engine,0x2ebc28+0x78*i)==s.leader){s.slot=i;++hits;}
        require(hits==1&&member<std::int32_t>(s.leader,0x3550)==s.slot+1&&member<std::int32_t>(s.leader,0x78)==1,"leader_identity","Leader is not a unique indexed player slot");
        auto vt=member<std::uint64_t>(s.leader);require(vt>=module&&vt-module<=image_size&&0x3d0<=image_size-(vt-module)&&member<std::uint64_t>(vt,0x3c8)==module+profile.function_rva,"leader_vtable","Leader implementation differs");
        require(member<std::int32_t>(s.engine,0x2c717c)==0,"world_blocked","Native SP blocked field is active");
        s.hp=member<float>(s.leader,0x1088);require(std::isfinite(s.hp)&&s.hp>=1.f&&s.hp<=9999.f,"dead_or_invalid","Current leader HP is dead or invalid");
        auto maximum=member<std::int32_t>(s.engine,0x2c711c);s.sp_max=100*std::max(100,std::min(200,maximum));s.sp=member<std::int32_t>(s.manager,0x20e58);require(s.sp>=0&&s.sp<=s.sp_max,"invalid_sp","SP is outside its native bound");
        require(s.manager==member<std::uint64_t>(module,profile.manager_global_rva)&&s.engine==member<std::uint64_t>(s.manager,0x1e00)&&s.engine==member<std::uint64_t>(module,profile.engine_global_rva)&&s.leader==member<std::uint64_t>(s.engine,0x2e61f8)&&s.leader==member<std::uint64_t>(s.engine,0x2ebc28+0x78*s.slot),"world_drift","World roots changed during snapshot");s.coherent=true;return s;
    }
    Result attach_to(DWORD id,const Profile& p) {
        std::lock_guard<std::mutex> guard(mutex);
        try {
            require(!process,"already_attached","Session is already attached");require(!retained&&pending_threads.empty()&&code==0&&data==0,"cleanup_pending","Previous target cleanup must finish before attaching again");code=data=code_identity=data_identity=0;retained=false;allocated_here=false;profile=p;pid=id;thread_owner=GetCurrentThreadId();HANDLE stable_owner=nullptr;require(DuplicateHandle(GetCurrentProcess(),GetCurrentThread(),GetCurrentProcess(),&stable_owner,SYNCHRONIZE|THREAD_QUERY_LIMITED_INFORMATION,FALSE,0),"owner_thread","Cannot retain original owner-thread identity");owner_thread_handle=Handle(stable_owner);
            process=Handle(OpenProcess(PROCESS_QUERY_INFORMATION|PROCESS_VM_READ|PROCESS_VM_WRITE|PROCESS_VM_OPERATION|SYNCHRONIZE,FALSE,pid));require(bool(process),"process_open","Cannot open target process");
            target_start=creation(process.h);require(target_alive(),"target_exited","Target already exited");
            std::wstring actual(32768,L'\0');DWORD length=DWORD(actual.size());require(QueryFullProcessImageNameW(process.h,0,actual.data(),&length),"process_path","Cannot read target executable path");actual.resize(length);
            require(canonical(actual)==canonical(profile.path),"path_mismatch","Target executable path is unsupported");
            Image disk(profile.path);require(disk.bytes.size()==profile.identity.size&&disk.nt.FileHeader.Machine==profile.identity.machine&&sha256(disk.bytes)==profile.identity.sha256,"version_mismatch","Executable size, architecture or SHA256 differs");image_size=disk.nt.OptionalHeader.SizeOfImage;
            require(profile.context_rva<=profile.hook_rva&&std::uint64_t(profile.hook_rva)+14<=std::uint64_t(profile.context_rva)+profile.context_size,"profile","Invalid HP profile");
            require(disk.at(profile.hook_rva,14)==Bytes(original.begin(),original.end())&&disk.signature_count()==1,"signature","Expected timing signature is not unique in executable sections");expected_context=disk.at(profile.context_rva,profile.context_size);
            Handle modules(CreateToolhelp32Snapshot(TH32CS_SNAPMODULE|TH32CS_SNAPMODULE32,pid));require(bool(modules),"module","Cannot snapshot target main module");MODULEENTRY32W entry{};entry.dwSize=sizeof entry;
            require(Module32FirstW(modules.h,&entry)&&canonical(entry.szExePath)==canonical(profile.path),"module","Loaded main module path differs");module=reinterpret_cast<std::uint64_t>(entry.modBaseAddr);
            IMAGE_DOS_HEADER dos{};read(process.h,module,&dos,sizeof dos);IMAGE_NT_HEADERS64 nt{};require(dos.e_magic==IMAGE_DOS_SIGNATURE&&dos.e_lfanew>0&&dos.e_lfanew<0x100000,"architecture","Invalid loaded module header");read(process.h,module+dos.e_lfanew,&nt,sizeof nt);
            require(nt.Signature==IMAGE_NT_SIGNATURE&&nt.FileHeader.Machine==IMAGE_FILE_MACHINE_AMD64&&nt.OptionalHeader.SizeOfImage==disk.nt.OptionalHeader.SizeOfImage&&entry.modBaseSize==disk.nt.OptionalHeader.SizeOfImage,"architecture","Loaded module architecture/size differs");
            auto mutex_name=(profile.passive?L"Local\\Ys8VitalsV2-resource-":L"Local\\Ys8VitalsV2-sp-")+std::to_wstring(pid)+L"-"+std::to_wstring(target_start);
            exclusive=Handle(CreateMutexW(nullptr,FALSE,mutex_name.c_str()));require(bool(exclusive),"exclusive","Cannot create per-target lock");DWORD wait=WaitForSingleObject(exclusive.h,0);require(wait==WAIT_OBJECT_0||wait==WAIT_ABANDONED,"busy","Another controller holds this target");owns_mutex=true;
            auto current=read_bytes(process.h,module+profile.hook_rva,14);
            if(current!=Bytes(original.begin(),original.end())) {
                require(current[0]==0xff&&current[1]==0x25&&current[2]==0&&current[3]==0&&current[4]==0&&current[5]==0,"foreign_hook","Unknown hook or timing bytes; refusing writes");
                std::uint64_t stub=0;std::memcpy(&stub,current.data()+6,8);require(stub>=stub_offset,"ownership","Invalid hook pointer");code=stub-stub_offset;code_identity=code;
                CodeHeader h{};read(process.h,code,&h,sizeof h);require(std::memcmp(h.marker,magic,8)==0&&h.format==version&&h.size==sizeof h&&h.hook==module+profile.hook_rva&&h.target_start==target_start&&h.target_pid==pid&&std::string(h.file_hash,64)==profile.identity.sha256,"foreign_hook","Jump is not an exact known backend hook");data=h.state;data_identity=data;our_patch=patch(code);verify_owned();
                require(!owner_alive(remote.owner_pid,remote.owner_start),"busy","Known hook still has a live controller");
                neutralize();DWORD owner=GetCurrentProcessId();auto start=creation(GetCurrentProcess());write(process.h,data+offsetof(RemoteState,owner_pid),&owner,4);write(process.h,data+offsetof(RemoteState,owner_start),&start,8);installed=true;begin_heartbeat();return success();
            }
            validate_context(false);if(profile.passive)return success();MEMORY_BASIC_INFORMATION hook_page{};require(VirtualQueryEx(process.h,reinterpret_cast<LPCVOID>(module+profile.hook_rva),&hook_page,sizeof hook_page)==sizeof hook_page&&hook_page.Protect==PAGE_EXECUTE_READ,"protection","Hook page is not ordinary executable read memory");
            allocated_here=true;data=reinterpret_cast<std::uint64_t>(VirtualAllocEx(process.h,nullptr,page_size,MEM_RESERVE|MEM_COMMIT,PAGE_READWRITE));require(data!=0,"allocate","Cannot allocate parameter page");data_identity=data;
            code=reinterpret_cast<std::uint64_t>(VirtualAllocEx(process.h,nullptr,page_size,MEM_RESERVE|MEM_COMMIT,PAGE_READWRITE));require(code!=0,"allocate","Cannot allocate code page");code_identity=code;
            remote={};std::memcpy(remote.marker,magic,8);remote.format=version;remote.size=sizeof remote;remote.target_pid=pid;remote.owner_pid=GetCurrentProcessId();remote.target_start=target_start;remote.owner_start=creation(GetCurrentProcess());remote.module=module;remote.hook=module+profile.hook_rva;remote.code=code;remote.data=data;remote.original_protect=hook_page.Protect;remote.factor=1;remote.threshold=heartbeat_limit;remote.settings=0;remote.manager_global=module+profile.manager_global_rva;remote.engine_global=module+profile.engine_global_rva;remote.function=module+profile.function_rva;remote.image_size=disk.nt.OptionalHeader.SizeOfImage;remote.outgoing_return=module+profile.outgoing_return_rva;remote.branch_target=module+profile.branch_rva;std::memcpy(remote.file_hash,profile.identity.sha256.c_str(),65);std::copy(original.begin(),original.end(),remote.saved);
            auto now=interrupt_time();require(now!=0,"time_source","Shared interrupt time did not yield a stable snapshot");remote.heartbeat_sequence=2;remote.heartbeat_low=DWORD(now);remote.heartbeat_high=DWORD(now>>32);
            write(process.h,data,&remote,sizeof remote);auto state_check=read_bytes(process.h,data,sizeof remote);require(std::memcmp(state_check.data(),&remote,sizeof remote)==0,"readback","Parameter page read-back differs");auto bytes=code_page(remote);write(process.h,code,bytes.data(),bytes.size());require(read_bytes(process.h,code,page_size)==bytes,"readback","Code page read-back differs");
            DWORD old=0;require(VirtualProtectEx(process.h,reinterpret_cast<LPVOID>(code),page_size,PAGE_EXECUTE_READ,&old),"protect","Cannot make code page RX");require(FlushInstructionCache(process.h,reinterpret_cast<LPCVOID>(code),page_size),"flush","Cannot flush code page");
            our_patch=patch(code);mutate_patch(Bytes(original.begin(),original.end()),our_patch,false);installed=true;begin_heartbeat();return success();
        } catch(const Failure& e) {
            last_error=e.what();if(!installed&&process&&allocated_here){bool fc=!code||VirtualFreeEx(process.h,reinterpret_cast<LPVOID>(code),0,MEM_RELEASE);bool fd=!data||VirtualFreeEx(process.h,reinterpret_cast<LPVOID>(data),0,MEM_RELEASE);if(fc)code=0;if(fd)data=0;retained=!(fc&&fd)||pending_suspend_count()!=0||pending_hook_protect!=0;}
            if(!installed&&!retained){release_local();}return failure(e);
        }
    }
};
Status Session::Impl::status() {
    std::lock_guard<std::mutex> guard(mutex);Status s;s.attached=installed;s.target_alive=target_alive();s.pid=pid;s.owner_thread=thread_owner;s.cleanup_exception=destructor_exception;s.code_address=code;s.data_address=data;s.suspend_calls=suspends;s.resume_calls=resumes;s.pending_suspend_count=static_cast<std::uint32_t>(pending_suspend_count());s.pending_hook_protect=pending_hook_protect;s.allocations_retained=retained||s.pending_suspend_count!=0||s.pending_hook_protect!=0;s.last_error=last_error;s.state=!process?"detached":(s.allocations_retained?"cleanup_pending":(s.target_alive?(s.attached?"attached":"unattached"):"target_exited"));
    if(s.attached&&s.target_alive)try {verify_owned();auto r=remote;s.options.lock_sp=r.settings==0x20;s.executions=r.executions;
        MEMORY_BASIC_INFORMATION m{};VirtualQueryEx(process.h,reinterpret_cast<LPCVOID>(code),&m,sizeof m);s.code_protect=m.Protect;VirtualQueryEx(process.h,reinterpret_cast<LPCVOID>(data),&m,sizeof m);s.data_protect=m.Protect;
    }catch(const Failure& e){s.state="ownership_error";s.last_error=e.what();}return s;
}
Result Session::Impl::detach() {
    std::lock_guard<std::mutex> guard(mutex);
#ifdef YS8_VITALS_TESTING
    if(fault==9)throw std::bad_alloc();
#endif
    try {
        if(!process){return success();}require(on_owner_thread(),"wrong_thread","Detach must run on the attaching thread");stop_heartbeat();
        if(!target_alive()){code=data=code_identity=data_identity=0;pending_threads.clear();pending_hook_protect=0;retained=false;release_local();return success();}
        require(retry_pending_threads(),"thread_resume","Owned target-thread suspend debt remains; retry detach");
        if(pending_hook_protect){auto current=read_bytes(process.h,module+profile.hook_rva,original.size());require(current==our_patch||current==Bytes(original.begin(),original.end()),"foreign_hook","Cannot restore owned protection over foreign hook bytes");require(restore_hook_protection(),"protect_restore","Owned hook-page protection remains; retry detach");}
        if(installed){verify_owned();neutralize();mutate_patch(our_patch,Bytes(original.begin(),original.end()),true);installed=false;}
        if(code||data){verify_cleanup_resources();require(free_owned_allocations(),"cleanup_pending","One or more owned remote allocations remain; retry detach");}
        retained=false;release_local();return success();
    }catch(const Failure& e){last_error=e.what();retained=retained||code!=0||data!=0||pending_suspend_count()!=0||pending_hook_protect!=0;return failure(e);}
}
struct Session::CleanupRegistry {
    SRWLOCK lock=SRWLOCK_INIT;
    Impl* head=nullptr;std::size_t count=0;
    struct Guard {
        SRWLOCK& held;
        explicit Guard(SRWLOCK& lock)noexcept:held(lock){AcquireSRWLockExclusive(&held);}
        ~Guard()noexcept{ReleaseSRWLockExclusive(&held);}
        Guard(const Guard&)=delete;Guard& operator=(const Guard&)=delete;
    };
};
Session::CleanupRegistry& Session::cleanup_registry(){
    // Pending target ownership must survive static destruction order. The
    // original owner explicitly drains entries while this process is alive.
    static auto* registry=new CleanupRegistry;return *registry;
}
std::size_t Session::pending_cleanup_count(){auto& registry=cleanup_registry();CleanupRegistry::Guard guard(registry.lock);return registry.count;}
std::vector<Status> Session::pending_cleanup_status(){
    auto& registry=cleanup_registry();CleanupRegistry::Guard guard(registry.lock);
    std::vector<Status> out;out.reserve(registry.count);for(auto* entry=registry.head;entry;entry=entry->retained_next)out.push_back(entry->status());return out;
}
Result Session::retry_pending_cleanup(std::vector<CleanupReceipt>* receipts){
    auto& registry=cleanup_registry();CleanupRegistry::Guard guard(registry.lock);Result first=success();
    for(auto** at=&registry.head;*at;){
        auto* entry=*at;if(!entry->on_owner_thread()){at=&entry->retained_next;continue;}
        CleanupReceipt receipt;receipt.before=entry->status();receipt.result=entry->detach();receipt.after=entry->status();
        if(receipts)receipts->push_back(receipt);
        if(receipt.result.ok){auto* next=entry->retained_next;*at=next;--registry.count;delete entry;}
        else{if(first.ok)first=receipt.result;at=&entry->retained_next;}
    }
    if(!first.ok)return first;
    if(registry.head)return {false,"wrong_thread","Retained cleanup requires its original live owner thread"};
    return success();
}
#ifdef YS8_VITALS_TESTING
void Session::test_pending_fault(int stage){auto& registry=cleanup_registry();CleanupRegistry::Guard guard(registry.lock);for(auto* entry=registry.head;entry;entry=entry->retained_next)if(entry->on_owner_thread()){std::lock_guard<std::mutex> held(entry->mutex);entry->inject_fault(stage);}}
#endif
Session::Session():impl_((cleanup_registry(),std::make_unique<Impl>())){}
Session::~Session()noexcept{
    if(!impl_)return;
    bool cleaned=false;
    try{cleaned=impl_->detach().ok;}catch(...){impl_->destructor_exception=true;}
    if(cleaned)return;
    if(impl_->stop)SetEvent(impl_->stop.h);
    try{std::lock_guard<std::mutex> held(impl_->mutex);impl_->stop_heartbeat();}catch(...){impl_->destructor_exception=true;}
    impl_->retained=true;
    auto& registry=cleanup_registry();CleanupRegistry::Guard guard(registry.lock);
    auto* pending=impl_.release();pending->retained_next=registry.head;registry.head=pending;++registry.count;
}
Result Session::attach(std::uint32_t pid) {Profile p{game_path,{5239296,IMAGE_FILE_MACHINE_AMD64,game_hash},0x1bdc0c,0x1bdbe5,0x50,0x4f90d0,0x4f90c8,0x1bc210,0,0x1be127,false};return impl_->attach_to(pid,p);}
Result Session::attach_passive(std::uint32_t pid) {Profile p{game_path,{5239296,IMAGE_FILE_MACHINE_AMD64,game_hash},0x1bdc0c,0x1bdbe5,0x50,0x4f90d0,0x4f90c8,0x1bc210,0,0x1be127,true};return impl_->attach_to(pid,p);}
#ifdef YS8_VITALS_TESTING
Result Session::attach_fixture(std::uint32_t pid,const TestTarget& p){return impl_->attach_to(pid,{p.exact_path,p.identity,p.sp_hook_rva,p.sp_context_rva,p.sp_context_size,p.manager_global_rva,p.engine_global_rva,p.function_rva,p.outgoing_return_rva,p.sp_branch_rva,p.resource_only});}
void Session::test_fault(int stage){std::lock_guard<std::mutex> held(impl_->mutex);impl_->inject_fault(stage);}
#endif
Result Session::set_options(const Options& o) {
    std::lock_guard<std::mutex> guard(impl_->mutex);
    bool publication_started=false;
    try {
        require(ys8vitals::valid_sp_options(o),"unsupported_contract","SP adapter supports only lock_sp with neutral HP and damage options");
        require(impl_->on_owner_thread(),"wrong_thread","Options must run on the attaching thread");
        require(impl_->installed&&impl_->target_alive(),"not_attached","No live attached target");require(impl_->retry_pending_threads(),"thread_resume","Outstanding target-thread suspend debt could not be cleared");impl_->verify_owned();
        publication_started=true;DWORD neutral=0;write(impl_->process.h,impl_->data+offsetof(RemoteState,settings),&neutral,4);
        if(!o.lock_sp){DWORD check=1;read(impl_->process.h,impl_->data+offsetof(RemoteState,settings),&check,4);require(check==0,"readback","Neutral SP option readback differs");return success();}
        auto current=impl_->snapshot();std::uint64_t bound[3]={current.manager,current.engine,current.leader};write(impl_->process.h,impl_->data+offsetof(RemoteState,bound_manager),bound,sizeof bound);require(read_bytes(impl_->process.h,impl_->data+offsetof(RemoteState,bound_manager),sizeof bound)==Bytes(reinterpret_cast<unsigned char*>(bound),reinterpret_cast<unsigned char*>(bound)+sizeof bound),"readback","Bound world readback mismatch");
        // Publish the lock with an immediate refill. The hook protects the
        // native negative-delta path, while this one-shot write also fixes a
        // value already spent before the user clicked the control.
        write(impl_->process.h,current.manager+0x20e58,&current.sp_max,4);
        std::int32_t check_sp=0;read(impl_->process.h,current.manager+0x20e58,&check_sp,4);require(check_sp==current.sp_max,"readback","Immediate SP refill readback differs");
        DWORD settings=0x20,check=0;
        write(impl_->process.h,impl_->data+offsetof(RemoteState,settings),&settings,4);read(impl_->process.h,impl_->data+offsetof(RemoteState,settings),&check,4);require(check==settings,"readback","Atomic option readback mismatch");
        return success();
    }catch(const Failure& e){impl_->last_error=e.what();if(impl_->pending_suspend_count())impl_->retained=true;if(publication_started&&impl_->installed&&impl_->data&&impl_->target_alive()){DWORD zero=0;SIZE_T done=0;WriteProcessMemory(impl_->process.h,reinterpret_cast<void*>(impl_->data+offsetof(RemoteState,settings)),&zero,4,&done);}return failure(e);}
}

Result Session::read_state(State& out){out={};return {false,"unsupported_contract","Resource state is provided by the HP adapter"};}
Result Session::refill_hp(){return {false,"unsupported_contract","Resource refill is provided by the HP adapter"};}
Result Session::refill_sp(){return {false,"unsupported_contract","Resource refill is provided by the HP adapter"};}

Status Session::status(){return impl_->status();}
Result Session::detach(){return impl_->detach();}
}
