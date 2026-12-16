#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include "../portable.h"
#include <tlhelp32.h>
#include <bcrypt.h>
#include "hp_backend.h"
#include "hp_max_policy.h"
#include "ailment_policy.h"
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

namespace ys8hpdetail {
namespace {
using Bytes=std::vector<unsigned char>;
constexpr std::array<unsigned char,19> original={0x48,0x8b,0xf9,0x44,0x0f,0x28,0xe1,0x45,0x0f,0x57,0xc0,0x48,0x83,0xb8,0x10,0xa4,0x19,0,0};
constexpr std::size_t page_size=4096, stub_offset=128;
constexpr DWORD version=2, heartbeat_limit=240;
constexpr char magic[8]={'Y','S','8','V','I','T','2',0};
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
extern "C" unsigned char vitals_stub_begin[],vitals_stub_end[],vitals_stub_state[],vitals_stub_resume[];
static_assert(offsetof(RemoteState,executions)==88 && offsetof(RemoteState,missed)==80 && offsetof(RemoteState,settings)==204);
static_assert(offsetof(RemoteState,manager_global)==208 && offsetof(RemoteState,engine_global)==216 && offsetof(RemoteState,function)==224 && offsetof(RemoteState,image_size)==232 && offsetof(RemoteState,module)==40);
static_assert(offsetof(RemoteState,heartbeat_sequence)==240 && offsetof(RemoteState,heartbeat_low)==244 && offsetof(RemoteState,heartbeat_high)==248);
static_assert(offsetof(RemoteState,bound_manager)==256 && offsetof(RemoteState,bound_engine)==264 && offsetof(RemoteState,bound_leader)==272 && offsetof(RemoteState,outgoing_return)==280 && offsetof(RemoteState,branch_target)==288);
Bytes code_page(const RemoteState& s) {
    Bytes b(page_size,0xcc);CodeHeader h{};std::memcpy(h.marker,magic,8);h.format=version;h.size=sizeof h;h.state=s.data;h.hook=s.hook;h.target_start=s.target_start;h.target_pid=s.target_pid;std::memcpy(h.file_hash,s.file_hash,65);std::memcpy(b.data(),&h,sizeof h);
    const auto count=static_cast<std::size_t>(vitals_stub_end-vitals_stub_begin);
    require(stub_offset+count<page_size,"stub","HP stub exceeds its page");
    std::copy(vitals_stub_begin,vitals_stub_end,b.begin()+stub_offset);
    const auto state_offset=stub_offset+(vitals_stub_state-vitals_stub_begin);
    const auto resume_offset=stub_offset+(vitals_stub_resume-vitals_stub_begin);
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
    std::uint64_t assisted_engine=0;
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
                unsigned char current[19]{};SIZE_T done=0;
                if(!ReadProcessMemory(process.h,reinterpret_cast<LPCVOID>(module+profile.hook_rva),current,sizeof current,&done)||done!=sizeof current||!std::equal(our_patch.begin(),our_patch.end(),current))break;
                if(!WriteProcessMemory(process.h,reinterpret_cast<LPVOID>(data+offsetof(RemoteState,missed)),&zero,sizeof zero,&done)||done!=sizeof zero)break;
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
    void release_local(){stop_heartbeat();if(retained||!pending_threads.empty()||pending_hook_protect||code||data)return;if(owns_mutex){ReleaseMutex(exclusive.h);owns_mutex=false;}exclusive=Handle();process=Handle();assisted_engine=0;installed=false;pid=0;code_identity=data_identity=0;}
    void validate_context(bool hooked){auto bytes=read_bytes(process.h,module+profile.context_rva,profile.context_size);auto offset=profile.hook_rva-profile.context_rva;
        if(hooked)std::copy(original.begin(),original.end(),bytes.begin()+offset);
        require(bytes==expected_context,"context_mismatch","Loaded timing context differs from supported file");}
    void load_remote() {read(process.h,data,&remote,sizeof remote);}
    void neutralize(){DWORD settings=0;write(process.h,data+offsetof(RemoteState,settings),&settings,4);float one=1,check=0;LONG zero=0;write(process.h,data+offsetof(RemoteState,factor),&one,4);read(process.h,data+offsetof(RemoteState,factor),&check,4);require(check==1.f,"readback","Neutral factor read-back differs");write(process.h,data+offsetof(RemoteState,missed),&zero,4);}
    void protection(std::uint64_t at,DWORD expected){MEMORY_BASIC_INFORMATION m{};require(VirtualQueryEx(process.h,reinterpret_cast<LPCVOID>(at),&m,sizeof m)==sizeof m&&m.State==MEM_COMMIT&&m.Protect==expected,"protection","Remote allocation protection differs");}
    void verify_owned() {
        require(read_bytes(process.h,module+profile.hook_rva,19)==our_patch,"foreign_hook","Hook no longer belongs to this backend");
        load_remote();require(std::memcmp(remote.marker,magic,8)==0&&remote.format==version&&remote.size==sizeof remote&&remote.target_pid==pid&&remote.target_start==target_start&&remote.hook==module+profile.hook_rva&&remote.module==module&&remote.code==code&&remote.data==data&&remote.threshold==heartbeat_limit&&std::memcmp(remote.saved,original.data(),19)==0&&std::string(remote.file_hash,64)==profile.identity.sha256,"ownership","Unrecognized hook metadata");
        require(remote.manager_global==module+profile.manager_global_rva&&remote.engine_global==module+profile.engine_global_rva&&remote.function==module+profile.function_rva&&remote.image_size==image_size,"ownership","HP immutable world metadata differs");
        require(remote.outgoing_return==module+profile.outgoing_return_rva&&remote.branch_target==module+profile.branch_rva,"ownership","Native continuation metadata differs");
        require(read_bytes(process.h,code,page_size)==code_page(remote),"foreign_stub","Owned code page differs from expected stub");protection(code,PAGE_EXECUTE_READ);protection(data,PAGE_READWRITE);validate_context(true);
    }
    void verify_cleanup_resources(){
        require(read_bytes(process.h,module+profile.hook_rva,19)==Bytes(original.begin(),original.end()),"foreign_hook","Hook bytes changed after detach; retained allocations will not be freed");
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
            if(!threads.instruction_outside(module+profile.hook_rva,19)||(removing&&!threads.instruction_outside(code,page_size))) {require(threads.resume(),"thread_resume","Cannot resume a suspended target thread");Sleep(1);continue;}
            require(read_bytes(process.h,module+profile.hook_rva,19)==from,"foreign_hook","Patch bytes changed before protected mutation");
            validate_context(removing);
            if(fault==1){fault=0;fail("test_fault","Injected failure after real thread suspension");}
            DWORD old=0;require(VirtualProtectEx(process.h,reinterpret_cast<LPVOID>(module+profile.hook_rva),19,PAGE_EXECUTE_READWRITE,&old),"protect","Cannot temporarily unlock hook page");
            pending_hook_protect=old;bool protection_restored=false;
            try {
                write(process.h,module+profile.hook_rva,to.data(),to.size());
                require(read_bytes(process.h,module+profile.hook_rva,to.size())==to,"readback","Patch read-back differs");
                if(fault==2){fault=0;fail("test_fault","Injected failure after real patch publication");}
                require(FlushInstructionCache(process.h,reinterpret_cast<LPCVOID>(module+profile.hook_rva),19),"flush","Cannot flush hook instruction cache");
                require(restore_hook_protection(),"protect_restore","Cannot restore hook page protection");protection_restored=true;
            } catch(...) {
                bool restored=false;try{write(process.h,module+profile.hook_rva,from.data(),from.size());restored=read_bytes(process.h,module+profile.hook_rva,from.size())==from;FlushInstructionCache(process.h,reinterpret_cast<LPCVOID>(module+profile.hook_rva),19);}catch(...){}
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
    static std::uint64_t address(std::uint64_t base,std::uint64_t offset,std::size_t size=1){
        constexpr std::uint64_t last=0x00007fffffffffff;
        require(base>=0x10000&&base<=last&&offset<=last-base&&size&&size-1<=last-(base+offset),"unreadable_world","World address is noncanonical or overflows");return base+offset;
    }
    void range(std::uint64_t at,std::size_t size,bool writable=false){
        address(at,0,size);const auto end=at+size;
        for(auto cursor=at;cursor<end;){MEMORY_BASIC_INFORMATION m{};
            require(VirtualQueryEx(process.h,reinterpret_cast<LPCVOID>(cursor),&m,sizeof m)==sizeof m&&m.State==MEM_COMMIT&&!(m.Protect&(PAGE_NOACCESS|PAGE_GUARD)),"unreadable_world","World range is not fully committed and accessible");
            const auto protect=m.Protect&0xff;const bool readable=protect==PAGE_READONLY||protect==PAGE_READWRITE||protect==PAGE_WRITECOPY||protect==PAGE_EXECUTE_READ||protect==PAGE_EXECUTE_READWRITE||protect==PAGE_EXECUTE_WRITECOPY;
            const bool writeable=protect==PAGE_READWRITE||protect==PAGE_WRITECOPY||protect==PAGE_EXECUTE_READWRITE||protect==PAGE_EXECUTE_WRITECOPY;
            const auto region=reinterpret_cast<std::uint64_t>(m.BaseAddress);
            require(readable&&(!writable||writeable)&&m.RegionSize&&region<=cursor&&m.RegionSize<=0x0000800000000000ull-region,"unreadable_world","World protection or extent is unsupported");
            const auto next=region+m.RegionSize;require(next>cursor,"unreadable_world","World range failed to advance");cursor=std::min(end,next);
        }
    }
    void checked_read(std::uint64_t at,void* out,std::size_t size){
        // The game allocates a contiguous multi-GB arena. Asking Windows
        // for its entire remaining extent per field costs tens of ms.
        // Check just the requested span and reject failed or short reads.
        address(at,0,size);
        SIZE_T copied=0;
        require(ReadProcessMemory(process.h,reinterpret_cast<LPCVOID>(at),out,size,&copied)&&copied==size,
                "unreadable_world","World field is not fully readable");
    }
    template<class T>T value(std::uint64_t at){T out{};checked_read(at,&out,sizeof out);return out;}
    template<class T>T field(std::uint64_t base,std::uint64_t offset){return value<T>(address(base,offset,sizeof(T)));}
    void maximum(State& s){
        try{
            const auto extra=field<float>(s.leader,0x10c4),base=field<float>(s.leader,0x1084),temp=field<float>(s.leader,0x10c0);
            s.hp_base=base;s.hp_temporary=temp;s.hp_supplementary=extra;
            const auto equipment=field<std::uint64_t>(s.leader,0x37b8);require(equipment!=0,"unsupported_hp_max","Equipment record is null");
            const auto flag=field<unsigned char>(equipment,0x127);std::int64_t sum=0;
            if(flag){
                const auto definitions=field<std::uint64_t>(s.engine,0x2e0b88);
                value<unsigned char>(definitions);
                for(const auto offset:{0x150u,0x154u,0x152u,0x156u,0x158u}){
                    const auto id=field<std::int16_t>(equipment,offset);if(id<=0||id>0x45b)continue;
                    std::array<unsigned char,0x58> entry{};checked_read(address(definitions,std::uint64_t(id)*0x58,entry.size()),entry.data(),entry.size());
                    std::int32_t category=0;std::memcpy(&category,entry.data()+0x48,4);if(category<0||category>3)continue;
                    std::uint64_t effects=0;std::memcpy(&effects,entry.data()+0x50,8);if(!effects)continue;
                    std::array<std::int32_t,12> pairs{};checked_read(address(effects,0,sizeof pairs),pairs.data(),sizeof pairs);
                    for(unsigned j=0;j<6;++j)if(pairs[2*j]==0x1b)require(hpmax::accumulate(sum,pairs[2*j+1]),"unsupported_hp_max","Equipment effect sum overflows int32");
                }
            }
            s.hp_equipment_enabled=flag!=0;s.hp_equipment_sum=sum;s.hp_inputs_read=true;
            const auto result=hpmax::maximum(base,temp,extra,s.hp,flag!=0,sum);s.hp_supported=result.supported;s.hp_max=result.value;s.hp_reason=result.reason;
            if(s.hp_supported)range(address(s.leader,0x1088,4),4,true);
        }catch(const Failure& e){s.hp_supported=false;s.hp_max=0;s.hp_reason=e.what();}
    }
    State snapshot(bool include_resources=true){
        State s;s.manager=field<std::uint64_t>(module,profile.manager_global_rva);require(s.manager!=0,"world_unavailable","Manager is null");
        s.engine=field<std::uint64_t>(s.manager,0x1e00);require(s.engine&&s.engine==field<std::uint64_t>(module,profile.engine_global_rva),"world_unavailable","Engine roots differ");
        s.leader=field<std::uint64_t>(s.engine,0x2e61f8);require(s.leader!=0,"world_unavailable","Current leader is null");
        constexpr int slot_count=20;
        constexpr std::size_t slot_stride=0x78;
        std::array<unsigned char,(slot_count-1)*slot_stride+sizeof(std::uint64_t)> slots{};
        checked_read(address(s.engine,0x2ebc28,slots.size()),slots.data(),slots.size());
        int hits=0;
        for(int i=0;i<slot_count;++i){
            std::uint64_t actor=0;
            std::memcpy(&actor,slots.data()+slot_stride*i,sizeof actor);
            if(actor==s.leader){s.slot=i;++hits;}
        }
        require(hits==1&&field<std::int32_t>(s.leader,0x3550)==s.slot+1&&field<std::int32_t>(s.leader,0x78)==1,"leader_identity","Leader is not a unique indexed player slot");
        const auto vt=value<std::uint64_t>(s.leader);require(vt>=module&&vt-module<=image_size&&image_size-(vt-module)>=0x3d0&&field<std::uint64_t>(vt,0x3c8)==address(module,profile.function_rva),"leader_vtable","Leader HP implementation differs");
        require(field<std::int32_t>(s.engine,0x2c717c)==0,"world_blocked","Native SP blocked field is active");
        s.hp=field<float>(s.leader,0x1088);require(std::isfinite(s.hp)&&s.hp>=1.f&&s.hp<=9999.f,"dead_or_invalid","Current leader HP is dead or invalid");
        if(include_resources){
            auto limit=field<std::int32_t>(s.engine,0x2c711c);s.sp_max=100*std::max(100,std::min(200,limit));s.sp=field<std::int32_t>(s.manager,0x20e58);require(s.sp>=0&&s.sp<=s.sp_max,"invalid_sp","SP is outside its native bound");
            maximum(s);
        }
        require(s.manager==field<std::uint64_t>(module,profile.manager_global_rva)&&s.engine==field<std::uint64_t>(s.manager,0x1e00)&&s.engine==field<std::uint64_t>(module,profile.engine_global_rva)&&s.leader==field<std::uint64_t>(s.engine,0x2e61f8)&&s.leader==field<std::uint64_t>(s.engine,0x2ebc28+0x78*s.slot),"world_drift","World roots changed during snapshot");s.coherent=true;return s;
    }
    State frozen_snapshot(){require(on_owner_thread(),"wrong_thread","Resource snapshot must run on attaching thread");require(retry_pending_threads(),"thread_resume","Outstanding target-thread suspend debt could not be cleared");ThreadGroup threads(pending_threads,suspends,resumes,injected_resume_failures);threads.freeze(pid);auto s=snapshot();require(threads.resume(),"thread_resume","Cannot resume snapshot threads");return s;}
    template<class Operation> Result with_world(Operation operation){
        try{
            require(on_owner_thread(),"wrong_thread","World operation must run on the attaching thread");
            require(bool(process)&&target_alive(),"not_attached","No live target");
            require(retry_pending_threads(),"thread_resume","Outstanding target-thread suspend debt could not be cleared");
            if(installed)verify_owned();
            ThreadGroup threads(pending_threads,suspends,resumes,injected_resume_failures);
            threads.freeze(pid);
            operation(snapshot(false));
            require(threads.resume(),"thread_resume","Cannot resume world operation threads");
            return success();
        }catch(const Failure& e){
            last_error=e.what();
            if(pending_suspend_count())retained=true;
            return failure(e);
        }
    }
    InventorySnapshot inventory(const State& state){
        InventoryQuantities totals{};
        InventoryFlags flags{};
        checked_read(address(state.manager,inventory_quantity_offset+inventory_first_id*2,sizeof totals),totals.data(),sizeof totals);
        checked_read(address(state.manager,inventory_flags_offset+inventory_first_id/4,sizeof flags),flags.data(),sizeof flags);
        InventorySnapshot view;
        view.manager=state.manager;view.engine=state.engine;view.leader=state.leader;
        for(std::size_t i=0;i<view.items.size();++i){
            const auto item=inventory_item(material::Ids[i],totals,flags);
            require(item.quantity>=0&&item.quantity<=999,"inventory_state","Inventory amount is outside the supported range");
            view.items[i]=item;
        }
        return view;
    }
    Result refill(bool hp,State* after,DWORD foreground_pid=0){
        if(after)*after={};
        try{
            require(bool(process)&&target_alive(),"not_attached","No live target");
            if(foreground_pid){
                DWORD current=0;
                GetWindowThreadProcessId(GetForegroundWindow(),&current);
                require(current==pid&&current==foreground_pid&&!retained&&pending_threads.empty()&&!pending_hook_protect,
                        "inactive","Foreground game or session changed");
            }else{
                require(on_owner_thread(),"wrong_thread","Refill must run on attaching thread");
                require(retry_pending_threads(),"thread_resume","Outstanding target-thread suspend debt could not be cleared");
            }
            if(installed)verify_owned();
            const auto initial=snapshot();
            auto state=snapshot();
            require(initial.manager==state.manager&&initial.engine==state.engine&&
                    initial.leader==state.leader&&initial.slot==state.slot,
                    "world_drift","Player changed during refill");
            // Damage and skill costs can advance between snapshots. Recheck
            // identity and bounds using the latest value before filling.
            require(field<std::uint64_t>(module,profile.manager_global_rva)==state.manager&&
                    field<std::uint64_t>(module,profile.engine_global_rva)==state.engine&&
                    field<std::uint64_t>(state.engine,0x2e61f8)==state.leader&&
                    field<std::int32_t>(state.engine,0x2c717c)==0,
                    "world_drift","Player changed before refill");
            if(hp){
                require(state.hp_supported,"unsupported_hp_max",state.hp_reason.c_str());
                require(initial.hp_supported&&initial.hp_max==state.hp_max,
                        "world_drift","HP limit changed during refill");
                const auto destination=address(state.leader,0x1088,sizeof state.hp);
                state.hp=value<float>(destination);
                require(state.hp>=1.f&&state.hp<=state.hp_max,"dead_or_invalid","HP no longer in valid range");
                if(state.hp!=state.hp_max){
                    write(process.h,destination,&state.hp_max,sizeof state.hp_max);
                    state.hp=value<float>(destination);
                    require(state.hp==state.hp_max,"readback","HP refill readback differs");
                }
            }else{
                const auto destination=address(state.manager,0x20e58,sizeof state.sp);
                state.sp=value<std::int32_t>(destination);
                require(initial.sp_max==state.sp_max&&state.sp>=0&&state.sp<=state.sp_max&&
                        field<float>(state.leader,0x1088)>=1.f,
                        "world_drift","SP limit or leader health changed before refill");
                if(state.sp!=state.sp_max){
                    range(destination,sizeof state.sp,true);
                    require(field<std::uint64_t>(module,profile.manager_global_rva)==state.manager&&
                            field<std::uint64_t>(state.engine,0x2e61f8)==state.leader&&
                            field<std::int32_t>(state.engine,0x2c717c)==0&&
                            100*std::clamp(field<std::int32_t>(state.engine,0x2c711c),100,200)==state.sp_max,
                            "world_drift","Player or SP limit changed before write");
                    write(process.h,destination,&state.sp_max,sizeof state.sp_max);
                    state.sp=value<std::int32_t>(destination);
                    require(state.sp==state.sp_max,"readback","SP refill readback differs");
                }
            }

            require(field<std::uint64_t>(module,profile.manager_global_rva)==state.manager&&
                    field<std::uint64_t>(module,profile.engine_global_rva)==state.engine&&
                    field<std::uint64_t>(state.engine,0x2e61f8)==state.leader,
                    "world_drift","Player changed before refill confirmation");
            if(after)*after=std::move(state);
            return success();
        }catch(const Failure& e){
            last_error=e.what();
            if(pending_suspend_count())retained=true;
            return failure(e);
        }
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
            require(profile.context_rva<=profile.hook_rva&&std::uint64_t(profile.hook_rva)+19<=std::uint64_t(profile.context_rva)+profile.context_size,"profile","Invalid HP profile");
            require(disk.at(profile.hook_rva,19)==Bytes(original.begin(),original.end())&&disk.signature_count()==1,"signature","Expected timing signature is not unique in executable sections");expected_context=disk.at(profile.context_rva,profile.context_size);
            Handle modules(CreateToolhelp32Snapshot(TH32CS_SNAPMODULE|TH32CS_SNAPMODULE32,pid));require(bool(modules),"module","Cannot snapshot target main module");MODULEENTRY32W entry{};entry.dwSize=sizeof entry;
            require(Module32FirstW(modules.h,&entry)&&canonical(entry.szExePath)==canonical(profile.path),"module","Loaded main module path differs");module=reinterpret_cast<std::uint64_t>(entry.modBaseAddr);
            IMAGE_DOS_HEADER dos{};read(process.h,module,&dos,sizeof dos);IMAGE_NT_HEADERS64 nt{};require(dos.e_magic==IMAGE_DOS_SIGNATURE&&dos.e_lfanew>0&&dos.e_lfanew<0x100000,"architecture","Invalid loaded module header");read(process.h,module+dos.e_lfanew,&nt,sizeof nt);
            require(nt.Signature==IMAGE_NT_SIGNATURE&&nt.FileHeader.Machine==IMAGE_FILE_MACHINE_AMD64&&nt.OptionalHeader.SizeOfImage==disk.nt.OptionalHeader.SizeOfImage&&entry.modBaseSize==disk.nt.OptionalHeader.SizeOfImage,"architecture","Loaded module architecture/size differs");
            auto mutex_name=L"Local\\Ys8VitalsV2-hp-"+std::to_wstring(pid)+L"-"+std::to_wstring(target_start);
            exclusive=Handle(CreateMutexW(nullptr,FALSE,mutex_name.c_str()));require(bool(exclusive),"exclusive","Cannot create per-target lock");DWORD wait=WaitForSingleObject(exclusive.h,0);require(wait==WAIT_OBJECT_0||wait==WAIT_ABANDONED,"busy","Another controller holds this target");owns_mutex=true;
            auto current=read_bytes(process.h,module+profile.hook_rva,19);
            if(current!=Bytes(original.begin(),original.end())) {
                require(!profile.passive,"foreign_hook","Resource-only attach requires the original HP instructions");
                require(current[0]==0xff&&current[1]==0x25&&current[2]==0&&current[3]==0&&current[4]==0&&current[5]==0&&current[14]==0x90,"foreign_hook","Unknown hook or timing bytes; refusing writes");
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
            // Inspecting a foreign or old-format jump does not confer ownership
            // of its allocations. Drop only speculative local identities.
            if(!installed&&!allocated_here){code=data=code_identity=data_identity=0;}
            if(!installed&&!retained){release_local();}return failure(e);
        }
    }
};
Status Session::Impl::status() {
    std::lock_guard<std::mutex> guard(mutex);Status s;s.attached=installed;s.target_alive=target_alive();s.pid=pid;s.owner_thread=thread_owner;s.cleanup_exception=destructor_exception;s.code_address=code;s.data_address=data;s.suspend_calls=suspends;s.resume_calls=resumes;s.pending_suspend_count=static_cast<std::uint32_t>(pending_suspend_count());s.pending_hook_protect=pending_hook_protect;s.allocations_retained=retained||s.pending_suspend_count!=0||s.pending_hook_protect!=0;s.last_error=last_error;s.state=!process?"detached":(s.allocations_retained?"cleanup_pending":(s.target_alive?(s.attached?"attached":"unattached"):"target_exited"));
    if(s.attached&&s.target_alive)try {verify_owned();auto r=remote;LONG seq=0;read(process.h,data+offsetof(RemoteState,sequence),&seq,4);s.telemetry_consistent=seq==r.sequence&&(seq&1)==0;s.options.lock_hp=(r.settings&16)!=0; s.options.damage_taken=(r.settings&3)==1?.75f:(r.settings&3)==2?.5f:(r.settings&3)==3?.25f:1.f;s.options.damage_dealt=((r.settings>>8)&7)==1?2.f:((r.settings>>8)&7)==2?3.f:((r.settings>>8)&7)==3?5.f:((r.settings>>8)&7)==4?10.f:((r.settings>>8)&7)==5?-1.f:1.f;s.requested_speed=s.options.damage_taken;s.executions=r.executions;s.engine_object=r.engine;s.raw_delta=r.raw;s.scaled_delta=r.scaled;s.heartbeat_fallback=r.fallback!=0;s.missed_updates=static_cast<DWORD>(r.missed);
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
Result Session::attach(std::uint32_t pid) {Profile p{game_path,{5239296,IMAGE_FILE_MACHINE_AMD64,game_hash},0x1bc23b,0x1bc210,0x60,0x4f90d0,0x4f90c8,0x1bc210,0x1c2e90,0,false};return impl_->attach_to(pid,p);}
Result Session::attach_passive(std::uint32_t pid) {Profile p{game_path,{5239296,IMAGE_FILE_MACHINE_AMD64,game_hash},0x1bc23b,0x1bc210,0x60,0x4f90d0,0x4f90c8,0x1bc210,0x1c2e90,0,true};return impl_->attach_to(pid,p);}
#ifdef YS8_VITALS_TESTING
Result Session::attach_fixture(std::uint32_t pid,const TestTarget& p){return impl_->attach_to(pid,{p.exact_path,p.identity,p.hook_rva,p.context_rva,p.context_size,p.manager_global_rva,p.engine_global_rva,p.function_rva,p.outgoing_return_rva,p.sp_branch_rva,p.resource_only});}
void Session::test_fault(int stage){std::lock_guard<std::mutex> held(impl_->mutex);impl_->inject_fault(stage);}
#endif
Result Session::set_options(const Options& o) {
    std::lock_guard<std::mutex> guard(impl_->mutex);
    try {
        require(valid_options(o),o.lock_sp?"unsupported_contract":"invalid_options",o.lock_sp?"SP lock is not part of this frozen module":"Incoming multiplier must be 1, .75, .5 or .25");
        require(impl_->on_owner_thread(),"wrong_thread","Options must run on the attaching thread");
        require(impl_->installed&&impl_->target_alive(),"not_attached","No live attached target");require(impl_->retry_pending_threads(),"thread_resume","Outstanding target-thread suspend debt could not be cleared");impl_->verify_owned();
        DWORD neutral=0;write(impl_->process.h,impl_->data+offsetof(RemoteState,settings),&neutral,4);
        if(o.lock_hp||o.damage_taken!=1.f||o.damage_dealt!=1.f){auto current=impl_->snapshot();std::uint64_t bound[3]={current.manager,current.engine,current.leader};write(impl_->process.h,impl_->data+offsetof(RemoteState,bound_manager),bound,sizeof bound);require(read_bytes(impl_->process.h,impl_->data+offsetof(RemoteState,bound_manager),sizeof bound)==Bytes(reinterpret_cast<unsigned char*>(bound),reinterpret_cast<unsigned char*>(bound)+sizeof bound),"readback","Bound world readback mismatch");}
        
        DWORD settings=(o.lock_hp?16u:0u)+(o.damage_taken==.75f?1u:o.damage_taken==.5f?2u:o.damage_taken==.25f?3u:0u)+(o.damage_dealt==2.f?256u:o.damage_dealt==3.f?512u:o.damage_dealt==5.f?768u:o.damage_dealt==10.f?1024u:o.damage_dealt==-1.f?1280u:0u),check=0;
        write(impl_->process.h,impl_->data+offsetof(RemoteState,settings),&settings,4);read(impl_->process.h,impl_->data+offsetof(RemoteState,settings),&check,4);require(check==settings,"readback","Atomic option readback mismatch");
        LONG zero=0;write(impl_->process.h,impl_->data+offsetof(RemoteState,missed),&zero,4);return success();
    }catch(const Failure& e){impl_->last_error=e.what();if(impl_->pending_suspend_count())impl_->retained=true;return failure(e);}
}

Result Session::read_state(State& out){std::lock_guard<std::mutex> guard(impl_->mutex);try{require(bool(impl_->process)&&impl_->target_alive(),"not_attached","No live target");require(impl_->on_owner_thread(),"wrong_thread","Resource snapshot must run on attaching thread");require(impl_->retry_pending_threads(),"thread_resume","Outstanding target-thread suspend debt could not be cleared");if(impl_->installed)impl_->verify_owned();out=impl_->frozen_snapshot();return success();}catch(const Failure&e){impl_->last_error=e.what();if(impl_->pending_suspend_count())impl_->retained=true;out={};return failure(e);}}
Result Session::refill_hp(State* after){std::lock_guard<std::mutex> guard(impl_->mutex);return impl_->refill(true,after);}
Result Session::refill_sp(State* after){std::lock_guard<std::mutex> guard(impl_->mutex);return impl_->refill(false,after);}
Result Session::refill_foreground(std::uint32_t pid,bool hp,State& after){
    std::lock_guard<std::mutex> guard(impl_->mutex);
    return impl_->refill(hp,&after,pid);
}
Result Session::clear_ailments(unsigned& shortened){
    std::lock_guard<std::mutex> guard(impl_->mutex);
    shortened=0;
    unsigned changed=0;
    const auto result=impl_->with_world([&](const State& state){
        const auto target=Impl::address(state.leader,ailments::duration_offset,sizeof(ailments::Timers));
        auto next=impl_->value<ailments::Timers>(target);
        require(ailments::expedite(next,changed),"ailment_state","Unrecognized active ailment durations");
        if(!changed)return;
        // Leave the timers positive so the next gameplay update calls its
        // own expiration routine and clears associated visual effects.
        impl_->range(target,sizeof(next),true);
        write(impl_->process.h,target,next.data(),sizeof(next));
        require(impl_->value<ailments::Timers>(target)==next,"readback","Ailment duration readback differs");
    });
    if(result.ok)shortened=changed;
    return result;
}
Result Session::refill_extra(){
    std::lock_guard<std::mutex> guard(impl_->mutex);
    return impl_->with_world([&](const State& state){
        // The native AddEX path uses the normal system-flag getters and
        // setters for indices 0x1bd (amount) and 0x1c2 (unlocked).
        constexpr std::uint64_t flags=0x2c6a10;
        constexpr std::int32_t full=100000;
        require(impl_->field<std::int32_t>(state.engine,flags+0x1c2*4)==1,"extra_locked","EX skill is not unlocked in this scene");
        const auto target=Impl::address(state.engine,flags+0x1bd*4,sizeof(full));
        const auto current=impl_->value<std::int32_t>(target);
        require(current>=0&&current<=full,"extra_state","EX amount is outside the native bounds");
        if(current==full)return;
        impl_->range(target,sizeof(full),true);
        write(impl_->process.h,target,&full,sizeof(full));
        require(impl_->value<std::int32_t>(target)==full,"readback","EX gauge readback differs");
    });
}
// Build 9885278 title update and native save picker. No save bytes are
// supplied by the trainer. The game's loader reads and validates the slot.
Result Session::continue_game(ContinueRequest& request){
    auto& session=*impl_;
    std::lock_guard<std::mutex> guard(session.mutex);
    try{
        require(session.on_owner_thread()&&session.process&&session.target_alive()&&
                !session.retained&&request.slot>=1&&request.slot<=255,"not_attached","Invalid session or slot");
        const auto base=session.module;
        auto integer=[&](std::uint64_t at){return session.value<int>(at);};
        auto pointer=[&](std::uint64_t at){return session.value<std::uint64_t>(at);};
        auto put=[&](std::uint64_t at,int value){
            session.range(at,sizeof value,true);
            write(session.process.h,at,&value,sizeof value);
        };
        const auto app=pointer(base+0x4f8e70);
        const auto engine=session.field<std::uint64_t>(app,0x172178);
        require(engine&&pointer(base+0x4f90d0)==0,"title_only","Not at the title menu");
        const auto title=pointer(engine+0x2f2050);
        const auto phase=engine+0x251bf0;
        require(title&&pointer(title)==engine,"title_only","Title menu is unavailable");
        if(request.stage==ContinueRequest::Idle){
            require(integer(phase)==7&&integer(title+0x4f8)==0&&integer(title+0x508)==0&&
                    integer(engine+0x2c705c)==0&&integer(title+8)>=0&&integer(title+8)<=6,
                    "title_only","Wait for the main menu");
            request.engine=engine;
            request.title=title;
            put(title+8,1);
            put(title+0x510,1);
            require(integer(phase)==7&&pointer(title)==engine,"title_only","Menu changed");
            put(phase,11);
            request.stage=ContinueRequest::Opening;
            return success();
        }
        require(engine==request.engine&&title==request.title,"title_only","Menu changed");
        if(integer(phase)==11)return success();
        require(integer(phase)==12&&integer(engine+0x2c705c)==1&&integer(base+0x4df2a0)==2&&
                integer(base+0x53558c)==1&&integer(base+0x4d9df8)==819200,
                "load_changed","Load dialog changed");
        const auto picker=base+0x535580;
        if(integer(picker+16)==0&&request.stage==ContinueRequest::Opening)return success();
        require(integer(picker+16)==1,"load_changed","Load selection interrupted");
        const int count=integer(base+0x533b8c);
        require(count>0&&count<=256,"load_changed","Unexpected slot count");
        std::array<int,256> slots{};
        session.checked_read(base+0x4deea0,slots.data(),count*sizeof(int));
        const int index=int(std::find(slots.begin(),slots.begin()+count,request.slot)-slots.begin());
        require(index<count,"load_changed","Save is absent from native list");
        constexpr int rows=5;
        const int page=std::min(index,std::max(0,count-rows));
        const int row=index-page;
        if(request.stage==ContinueRequest::Opening){
            const std::array<int,2> selection{index,page};
            session.range(picker,sizeof selection,true);
            write(session.process.h,picker,selection.data(),sizeof selection);
            request.index=index;
            request.stage=ContinueRequest::Selecting;
            return success();
        }
        // Moving the mouse can change the highlighted row. Only the verified
        // row on our chosen page may be returned to the game.
        const int highlighted=integer(picker);
        require(request.stage==ContinueRequest::Selecting&&index==request.index&&
                highlighted>=page&&highlighted<page+rows&&integer(picker+4)==page,"load_changed","Selection changed");
        const auto record=base+0x533b90+row*0x530;
        std::array<char,9> folder{};
        session.checked_read(record+8,folder.data(),folder.size());
        const auto expected="data"+std::to_string(10000+request.slot).substr(1);
        if(integer(record+4)==0||std::memcmp(folder.data(),expected.c_str(),9)!=0)return success();
        // The picker returns a visible row number after confirmation, not a slot ID.
        ThreadGroup threads(session.pending_threads,session.suspends,session.resumes,session.injected_resume_failures);
        threads.freeze(session.pid);
        session.checked_read(record+8,folder.data(),folder.size());
        const int original_row=integer(picker);
        require(integer(phase)==12&&integer(picker+4)==page&&
                integer(picker+16)==1&&integer(base+0x53558c)==1&&integer(record+4)!=0&&
                std::memcmp(folder.data(),expected.c_str(),9)==0,"load_changed","Selection changed");
        put(picker,row);
        try{put(picker+16,5);}catch(...){put(picker,original_row);throw;}
        request.stage=ContinueRequest::Submitted;
        require(threads.resume(),"thread_resume","Unable to resume loader");
        return success();
    }catch(const Failure& error){
        if(session.pending_suspend_count())session.retained=true;
        return failure(error);
    }
}
Result Session::reel_if_hooked(bool& assisted){
    auto& session=*impl_;
    std::lock_guard<std::mutex> guard(session.mutex);
    assisted=false;
    constexpr std::uint64_t fishing=0x2ec588,phase=0x2958,gauge=0x2948,progress=0x3b74;
    constexpr int reeling=14;
    try{
        require(session.on_owner_thread(),"wrong_thread","Fishing must run on the attaching thread");
        require(session.process&&session.target_alive(),"not_attached","No live target");
        const auto engine=session.field<std::uint64_t>(session.module,session.profile.engine_global_rva);
        if(!engine||session.field<int>(engine,fishing+phase)!=reeling){
            session.assisted_engine=0;
            return success();
        }
        // Leave normal decay, the last input and the catch entirely to the game.
        if(session.assisted_engine==engine)return success();
        require(!session.retained&&session.pending_threads.empty()&&!session.pending_hook_protect,
                "thread_resume","Pending cleanup");
        if(session.installed)session.verify_owned();
        const auto state=session.snapshot(false);
        if(state.engine!=engine||session.field<int>(engine,fishing+phase)!=reeling)return success();
        const auto widget=session.field<std::uint64_t>(engine,fishing+gauge);
        require(session.field<std::uint64_t>(engine,fishing)==engine&&widget&&
                session.value<std::uint64_t>(widget)==session.module+0x438c88,
                "fish_state","Fishing gauge identity differs");
        const auto target=Impl::address(engine,fishing+progress,sizeof(float)*4);
        session.range(target,sizeof(float),true);
        const auto values=session.value<std::array<float,4>>(target);
        const auto [pull,drift,loss,goal]=values;
        require(goal>=0.625f&&goal<=128.f&&goal==session.field<float>(engine,fishing+0x39a0)
                &&loss>=0.f&&loss<=1.f&&loss==session.field<float>(engine,fishing+0x39a4)
                &&pull>=0.f&&pull<=goal*3.f&&drift>=-goal*2.f&&drift<=goal,
                "fish_state","Fishing gauge values are inconsistent");
        const float near_full=goal-std::min(0.01f,goal*0.01f);
        if(pull+drift>=near_full){
            session.assisted_engine=engine;
            return success();
        }
        // The game is running. Reject an intervening cast, player change or input.
        if(session.field<std::uint64_t>(session.module,session.profile.engine_global_rva)!=engine||
           session.field<std::uint64_t>(engine,0x2e61f8)!=state.leader||
           session.field<int>(engine,0x2c717c)!=0||
           session.field<std::uint64_t>(engine,fishing)!=engine||
           session.field<std::uint64_t>(engine,fishing+gauge)!=widget||
           session.field<int>(engine,fishing+phase)!=reeling)return success();
        const auto latest=session.value<std::array<float,4>>(target);
        if(latest[0]!=pull||latest[2]!=loss||latest[3]!=goal||
           !(latest[1]>=-goal*2.f&&latest[1]<=goal))return success();
        const float next=near_full-latest[1];
        if(next<=pull||next+latest[1]>=goal)return success();
        write(session.process.h,target,&next,sizeof(next));
        session.assisted_engine=engine;
        assisted=true;
        return success();
    }catch(const Failure& error){return failure(error);}
}
Result Session::read_inventory(InventorySnapshot& out){
    std::lock_guard<std::mutex> guard(impl_->mutex);
    out={};
    InventorySnapshot fresh;
    const auto result=impl_->with_world([&](const State& state){fresh=impl_->inventory(state);});
    if(result.ok)out=fresh;
    return result;
}
Result Session::set_inventory_quantity(const InventorySnapshot& expected,std::size_t index,int quantity,InventorySnapshot& updated){
    if(index>=material::ItemCount||quantity==0){
        updated={};
        return index>=material::ItemCount?Result{false,"inventory_item","Unknown item"}:Result{false,"inventory_limit","Cannot discard a stack"};
    }
    material::Quantities amounts{};
    amounts[index]=quantity;
    return set_inventory_quantities(expected,amounts,updated);
}
Result Session::set_inventory_quantities(const InventorySnapshot& expected,const material::Quantities& amounts,InventorySnapshot& updated){
    std::lock_guard<std::mutex> guard(impl_->mutex);
    updated={};
    if(!expected)return {false,"inventory_item","Select a supported inventory item first"};
    InventorySnapshot fresh;
    const auto result=impl_->with_world([&](const State& state){
        fresh=impl_->inventory(state);
        require(fresh.manager==expected.manager&&fresh.engine==expected.engine&&fresh.leader==expected.leader,
                "inventory_stale","Game context changed; refresh the inventory");
        struct Change {std::uint64_t address;std::int16_t before,after;};
        std::array<Change,material::ItemCount> changes{};
        std::size_t count=0;
        for(std::size_t index=0;index<amounts.size();++index){
            const auto quantity=amounts[index];
            if(!quantity)continue;
            auto& current=fresh.items[index];
            require(current.quantity==expected.items[index].quantity&&current.obtained==expected.items[index].obtained,
                    "inventory_stale","The game changed the quantity; refresh the inventory");
            require(current.quantity>0&&current.obtained,"inventory_item","Only items already held can be edited");
            require(quantity>=1&&quantity<=inventory_limit(index,current.quantity),"inventory_limit","Quantity exceeds the supported bounds");
            if(quantity==current.quantity)continue;
            const auto target=Impl::address(state.manager,inventory_quantity_offset+std::uint64_t(material::Ids[index])*2,2);
            impl_->range(target,2,true);
            changes[count++]={target,static_cast<std::int16_t>(current.quantity),static_cast<std::int16_t>(quantity)};
            current.quantity=quantity;
        }
        auto store=[&](std::uint64_t target,std::int16_t quantity){
            write(impl_->process.h,target,&quantity,sizeof(quantity));
            require(impl_->value<std::int16_t>(target)==quantity,"readback","Inventory quantity readback differs");
        };
        std::size_t attempted=0;
        try{
            while(attempted<count){
                const auto& change=changes[attempted++];
                store(change.address,change.after);
            }
        }catch(const Failure&){
            bool restored=true;
            while(attempted){
                const auto& change=changes[--attempted];
                try{store(change.address,change.before);}catch(const Failure&){restored=false;}
            }
            require(restored,"inventory_partial","Could not confirm rollback; refresh the inventory");
            throw;
        }
    });
    if(result.ok)updated=fresh;
    return result;
}

Status Session::status(){return impl_->status();}
Result Session::detach(){return impl_->detach();}
}
