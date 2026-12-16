#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include "../../portable.h"
#include <tlhelp32.h>
#include <bcrypt.h>
#include "xp_backend.h"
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

extern "C" unsigned char xp_stub_start[],xp_stub_end[],xp_stub_data[],xp_stub_resume[];
namespace ys8xp {
namespace {
using Bytes=std::vector<unsigned char>;
constexpr std::array<unsigned char,14> original={0xf3,0x44,0x0f,0x10,0x52,0x28,0x41,0x8b,0xd9,0xba,0x2c,0x02,0x00,0x00};
constexpr std::size_t page_size=4096, stub_offset=128;
constexpr DWORD version=2, heartbeat_limit=5000000;
constexpr char magic[8]={'Y','S','8','X','P','0','2',0};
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
struct Profile {std::wstring path;FileIdentity identity;DWORD hook_rva=0,context_rva=0,context_size=0,manager_rva=0;};
struct RemoteState {
    char marker[8];DWORD format,size,target_pid,owner_pid;
    std::uint64_t target_start,owner_start,module,hook,code,data;
    DWORD original_protect;float factor;
    LONG missed;DWORD threshold;
    std::uint64_t executions,engine,manager_pointer;
    float raw,scaled;DWORD fallback;LONG sequence;
    char file_hash[65];unsigned char saved[14];DWORD heartbeat_sequence,heartbeat_reserved;std::uint64_t heartbeat_time;
};
struct CodeHeader {char marker[8];DWORD format,size;std::uint64_t state,hook,target_start;DWORD target_pid,reserved;char file_hash[65];};
static_assert(sizeof(CodeHeader)<=stub_offset);
void u64(Bytes& b,std::uint64_t n){for(int i=0;i<8;++i)b.push_back(static_cast<unsigned char>(n>>(8*i)));}
void op(Bytes& b,std::initializer_list<unsigned char> x){b.insert(b.end(),x);}
void absolute_jump(Bytes& b,std::uint64_t target){op(b,{0xff,0x25,0,0,0,0});u64(b,target);}
Bytes patch(std::uint64_t code){Bytes b;absolute_jump(b,code+stub_offset);return b;}
Bytes code_page(const RemoteState& s) {
    Bytes b(page_size,0xcc);CodeHeader h{};std::memcpy(h.marker,magic,8);h.format=version;h.size=sizeof h;h.state=s.data;h.hook=s.hook;h.target_start=s.target_start;h.target_pid=s.target_pid;std::memcpy(h.file_hash,s.file_hash,65);std::memcpy(b.data(),&h,sizeof h);
    static_assert(offsetof(RemoteState,factor)==76 && offsetof(RemoteState,missed)==80 && offsetof(RemoteState,executions)==88 && offsetof(RemoteState,engine)==96 && offsetof(RemoteState,manager_pointer)==104 && offsetof(RemoteState,raw)==112 && offsetof(RemoteState,scaled)==116 && offsetof(RemoteState,fallback)==120 && offsetof(RemoteState,sequence)==124 && offsetof(RemoteState,heartbeat_sequence)==208 && offsetof(RemoteState,heartbeat_time)==216,"XP assembly ABI drift");
    const auto n=std::size_t(xp_stub_end-xp_stub_start);require(n+stub_offset<page_size,"stub","XP stub exceeds page");Bytes c(xp_stub_start,xp_stub_end);std::memcpy(c.data()+(xp_stub_data-xp_stub_start),&s.data,8);auto resume=s.hook+14;std::memcpy(c.data()+(xp_stub_resume-xp_stub_start),&resume,8);std::copy(c.begin(),c.end(),b.begin()+stub_offset);return b;
}

bool alive(HANDLE p){return p&&WaitForSingleObject(p,0)==WAIT_TIMEOUT;}
bool owner_alive(DWORD pid,std::uint64_t start) {
    Handle p(OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION|SYNCHRONIZE,FALSE,pid));
    if(!p)return GetLastError()==ERROR_ACCESS_DENIED;
    return alive(p.h)&&creation(p.h)==start;
}
struct ThreadGroup {
    struct Entry {Handle handle;DWORD id;bool suspended=false;};std::vector<Entry> entries;
    std::uint64_t& suspends;std::uint64_t& resumes;bool resumed=false;
    ThreadGroup(std::uint64_t& s,std::uint64_t& r):suspends(s),resumes(r){}
    bool resume()noexcept {
        bool ok=true;for(auto it=entries.rbegin();it!=entries.rend();++it)if(it->handle&&it->suspended) {
            DWORD v=ResumeThread(it->handle.h);if(v==DWORD(-1)){ok=false;}else{++resumes;it->suspended=false;}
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
    Handle process,exclusive,stop;bool owns_mutex=false,installed=false,retained=false,allocated_here=false;DWORD pid=0,thread_owner=0;
    std::uint64_t target_start=0,module=0,code=0,data=0,suspends=0,resumes=0;
    Bytes expected_context,our_patch;Profile profile;RemoteState remote{};
    std::thread heartbeat;std::mutex mutex;std::string last_error;int fault=0;
    static std::uint64_t interrupt_time(){auto* p=reinterpret_cast<volatile DWORD*>(0x7ffe0008);for(unsigned i=0;i<16;++i){DWORD high=p[1],low=p[0];if(high==p[2])return(std::uint64_t(high)<<32)|low;}return 0;}
    bool target_alive()const{return alive(process.h);}
    void stop_heartbeat(){if(stop)SetEvent(stop.h);if(heartbeat.joinable())heartbeat.join();stop=Handle();}
    void begin_heartbeat(){stop=Handle(CreateEventW(nullptr,TRUE,FALSE,nullptr));require(bool(stop),"heartbeat","Cannot create heartbeat event");
        // Staging/readback/protection/patching can exceed the 500ms lease.
        // Publish once after installation, before attach returns; the periodic
        // owner then starts from that completed even sequence. Do not lengthen
        // the safety deadline to hide a stale initial publication.
        const auto time=interrupt_time();require(time!=0,"clock","Cannot publish initial live heartbeat");
        const DWORD initial=(remote.heartbeat_sequence&~1u)+2,odd=initial-1;
        write(process.h,data+offsetof(RemoteState,heartbeat_sequence),&odd,4);
        write(process.h,data+offsetof(RemoteState,heartbeat_time),&time,8);
        write(process.h,data+offsetof(RemoteState,heartbeat_sequence),&initial,4);
        remote.heartbeat_sequence=initial;remote.heartbeat_time=time;
        try {heartbeat=std::thread([this,initial]{
            DWORD seq=initial&~1u;while(WaitForSingleObject(stop.h,100)==WAIT_TIMEOUT) {
                unsigned char current[14]{};SIZE_T done=0;
                if(!ReadProcessMemory(process.h,reinterpret_cast<LPCVOID>(module+profile.hook_rva),current,14,&done)||done!=14||!std::equal(our_patch.begin(),our_patch.end(),current))break;
                const auto time=interrupt_time();if(!time)break;
                const DWORD odd=seq+1,even=seq+2;
                if(!WriteProcessMemory(process.h,reinterpret_cast<LPVOID>(data+offsetof(RemoteState,heartbeat_sequence)),&odd,4,&done)||done!=4)break;
                if(!WriteProcessMemory(process.h,reinterpret_cast<LPVOID>(data+offsetof(RemoteState,heartbeat_time)),&time,8,&done)||done!=8)break;
                if(!WriteProcessMemory(process.h,reinterpret_cast<LPVOID>(data+offsetof(RemoteState,heartbeat_sequence)),&even,4,&done)||done!=4)break;
                seq=even;
            }
        });}catch(const std::exception& e){fail("heartbeat_start",e.what());}
    }
    void release_local(){stop_heartbeat();if(owns_mutex){ReleaseMutex(exclusive.h);owns_mutex=false;}exclusive=Handle();process=Handle();installed=false;pid=0;}
    void validate_context(bool hooked){auto bytes=read_bytes(process.h,module+profile.context_rva,profile.context_size);auto offset=profile.hook_rva-profile.context_rva;
        if(hooked)std::copy(original.begin(),original.end(),bytes.begin()+offset);
        require(bytes==expected_context,"context_mismatch","Loaded timing context differs from supported file");}
    void load_remote() {read(process.h,data,&remote,sizeof remote);}
    void neutralize(){float one=1,check=0;LONG zero=0;write(process.h,data+offsetof(RemoteState,factor),&one,4);read(process.h,data+offsetof(RemoteState,factor),&check,4);require(check==1.f,"readback","Neutral factor read-back differs");write(process.h,data+offsetof(RemoteState,missed),&zero,4);}
    void protection(std::uint64_t at,DWORD expected){MEMORY_BASIC_INFORMATION m{};require(VirtualQueryEx(process.h,reinterpret_cast<LPCVOID>(at),&m,sizeof m)==sizeof m&&m.State==MEM_COMMIT&&m.Protect==expected,"protection","Remote allocation protection differs");}
    void verify_owned() {
        require(read_bytes(process.h,module+profile.hook_rva,14)==our_patch,"foreign_hook","Hook no longer belongs to this backend");
        load_remote();require(std::memcmp(remote.marker,magic,8)==0&&remote.format==version&&remote.size==sizeof remote&&remote.target_pid==pid&&remote.target_start==target_start&&remote.hook==module+profile.hook_rva&&remote.module==module&&remote.code==code&&remote.data==data&&remote.threshold==heartbeat_limit&&remote.manager_pointer==module+profile.manager_rva&&std::memcmp(remote.saved,original.data(),14)==0&&std::string(remote.file_hash,64)==profile.identity.sha256,"ownership","Unrecognized hook metadata");
        require(read_bytes(process.h,code,page_size)==code_page(remote),"foreign_stub","Owned code page differs from expected stub");protection(code,PAGE_EXECUTE_READ);protection(data,PAGE_READWRITE);validate_context(true);
    }
    void mutate_patch(const Bytes& from,const Bytes& to,bool removing) {
        for(int attempt=0;attempt<30;++attempt){ThreadGroup threads(suspends,resumes);threads.freeze(pid);
            if(!threads.instruction_outside(module+profile.hook_rva,14)||(removing&&!threads.instruction_outside(code,page_size))) {require(threads.resume(),"thread_resume","Cannot resume a suspended target thread");Sleep(1);continue;}
            require(read_bytes(process.h,module+profile.hook_rva,14)==from,"foreign_hook","Patch bytes changed before protected mutation");
            validate_context(removing);
            if(fault==1){fault=0;fail("test_fault","Injected failure after real thread suspension");}
            DWORD old=0;require(VirtualProtectEx(process.h,reinterpret_cast<LPVOID>(module+profile.hook_rva),14,PAGE_EXECUTE_READWRITE,&old),"protect","Cannot temporarily unlock hook page");
            bool protection_restored=false;
            try {
                write(process.h,module+profile.hook_rva,to.data(),to.size());
                require(read_bytes(process.h,module+profile.hook_rva,to.size())==to,"readback","Patch read-back differs");
                if(fault==2){fault=0;fail("test_fault","Injected failure after real patch publication");}
                require(FlushInstructionCache(process.h,reinterpret_cast<LPCVOID>(module+profile.hook_rva),14),"flush","Cannot flush hook instruction cache");
                DWORD ignored=0;require(VirtualProtectEx(process.h,reinterpret_cast<LPVOID>(module+profile.hook_rva),14,old,&ignored),"protect_restore","Cannot restore hook page protection");protection_restored=true;
            } catch(...) {
                bool restored=false;try{write(process.h,module+profile.hook_rva,from.data(),from.size());restored=read_bytes(process.h,module+profile.hook_rva,from.size())==from;FlushInstructionCache(process.h,reinterpret_cast<LPCVOID>(module+profile.hook_rva),14);}catch(...){}
                DWORD ignored=0;bool rollback_protect=protection_restored||VirtualProtectEx(process.h,reinterpret_cast<LPVOID>(module+profile.hook_rva),14,old,&ignored);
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
    Result attach_to(DWORD id,const Profile& p) {
        std::lock_guard<std::mutex> guard(mutex);
        try {
            require(!process,"already_attached","Session is already attached");code=data=0;retained=false;allocated_here=false;profile=p;pid=id;thread_owner=GetCurrentThreadId();
            process=Handle(OpenProcess(PROCESS_QUERY_INFORMATION|PROCESS_VM_READ|PROCESS_VM_WRITE|PROCESS_VM_OPERATION|SYNCHRONIZE,FALSE,pid));require(bool(process),"process_open","Cannot open target process");
            target_start=creation(process.h);require(target_alive(),"target_exited","Target already exited");
            std::wstring actual(32768,L'\0');DWORD length=DWORD(actual.size());require(QueryFullProcessImageNameW(process.h,0,actual.data(),&length),"process_path","Cannot read target executable path");actual.resize(length);
            require(canonical(actual)==canonical(profile.path),"path_mismatch","Target executable path is unsupported");
            Image disk(profile.path);require(disk.bytes.size()==profile.identity.size&&disk.nt.FileHeader.Machine==profile.identity.machine&&sha256(disk.bytes)==profile.identity.sha256,"version_mismatch","Executable size, architecture or SHA256 differs");
            require(profile.context_rva<=profile.hook_rva&&std::uint64_t(profile.hook_rva)+14<=std::uint64_t(profile.context_rva)+profile.context_size,"profile","Invalid timing profile");
            require(disk.at(profile.hook_rva,14)==Bytes(original.begin(),original.end())&&disk.signature_count()==1,"signature","Expected timing signature is not unique in executable sections");expected_context=disk.at(profile.context_rva,profile.context_size);
            Handle modules(CreateToolhelp32Snapshot(TH32CS_SNAPMODULE|TH32CS_SNAPMODULE32,pid));require(bool(modules),"module","Cannot snapshot target main module");MODULEENTRY32W entry{};entry.dwSize=sizeof entry;
            require(Module32FirstW(modules.h,&entry)&&canonical(entry.szExePath)==canonical(profile.path),"module","Loaded main module path differs");module=reinterpret_cast<std::uint64_t>(entry.modBaseAddr);
            IMAGE_DOS_HEADER dos{};read(process.h,module,&dos,sizeof dos);IMAGE_NT_HEADERS64 nt{};require(dos.e_magic==IMAGE_DOS_SIGNATURE&&dos.e_lfanew>0&&dos.e_lfanew<0x100000,"architecture","Invalid loaded module header");read(process.h,module+dos.e_lfanew,&nt,sizeof nt);
            require(nt.Signature==IMAGE_NT_SIGNATURE&&nt.FileHeader.Machine==IMAGE_FILE_MACHINE_AMD64&&nt.OptionalHeader.SizeOfImage==disk.nt.OptionalHeader.SizeOfImage&&entry.modBaseSize==disk.nt.OptionalHeader.SizeOfImage,"architecture","Loaded module architecture/size differs");
            auto mutex_name=L"Local\\Ys8XP-v1-"+std::to_wstring(pid)+L"-"+std::to_wstring(target_start);
            exclusive=Handle(CreateMutexW(nullptr,FALSE,mutex_name.c_str()));require(bool(exclusive),"exclusive","Cannot create per-target lock");DWORD wait=WaitForSingleObject(exclusive.h,0);require(wait==WAIT_OBJECT_0||wait==WAIT_ABANDONED,"busy","Another controller holds this target");owns_mutex=true;
            auto current=read_bytes(process.h,module+profile.hook_rva,14);
            if(current!=Bytes(original.begin(),original.end())) {
                require(current[0]==0xff&&current[1]==0x25&&current[2]==0&&current[3]==0&&current[4]==0&&current[5]==0,"foreign_hook","Unknown hook or timing bytes; refusing writes");
                std::uint64_t stub=0;std::memcpy(&stub,current.data()+6,8);require(stub>=stub_offset,"ownership","Invalid hook pointer");code=stub-stub_offset;
                CodeHeader h{};read(process.h,code,&h,sizeof h);require(std::memcmp(h.marker,magic,8)==0&&h.format==version&&h.size==sizeof h&&h.hook==module+profile.hook_rva&&h.target_start==target_start&&h.target_pid==pid&&std::string(h.file_hash,64)==profile.identity.sha256,"foreign_hook","Jump is not an exact known backend hook");data=h.state;our_patch=patch(code);verify_owned();
                require(!owner_alive(remote.owner_pid,remote.owner_start),"busy","Known hook still has a live controller");
                neutralize();DWORD owner=GetCurrentProcessId();auto start=creation(GetCurrentProcess());write(process.h,data+offsetof(RemoteState,owner_pid),&owner,4);write(process.h,data+offsetof(RemoteState,owner_start),&start,8);installed=true;begin_heartbeat();return success();
            }
            validate_context(false);MEMORY_BASIC_INFORMATION hook_page{};require(VirtualQueryEx(process.h,reinterpret_cast<LPCVOID>(module+profile.hook_rva),&hook_page,sizeof hook_page)==sizeof hook_page&&hook_page.Protect==PAGE_EXECUTE_READ,"protection","Hook page is not ordinary executable read memory");
            allocated_here=true;data=reinterpret_cast<std::uint64_t>(VirtualAllocEx(process.h,nullptr,page_size,MEM_RESERVE|MEM_COMMIT,PAGE_READWRITE));require(data!=0,"allocate","Cannot allocate parameter page");
            code=reinterpret_cast<std::uint64_t>(VirtualAllocEx(process.h,nullptr,page_size,MEM_RESERVE|MEM_COMMIT,PAGE_READWRITE));require(code!=0,"allocate","Cannot allocate code page");
            remote={};std::memcpy(remote.marker,magic,8);remote.format=version;remote.size=sizeof remote;remote.target_pid=pid;remote.owner_pid=GetCurrentProcessId();remote.target_start=target_start;remote.owner_start=creation(GetCurrentProcess());remote.module=module;remote.hook=module+profile.hook_rva;remote.code=code;remote.data=data;remote.original_protect=hook_page.Protect;remote.manager_pointer=module+profile.manager_rva;remote.factor=1;remote.threshold=heartbeat_limit;remote.heartbeat_sequence=2;remote.heartbeat_time=interrupt_time();require(remote.heartbeat_time!=0,"clock","Cannot read stable interrupt time");std::memcpy(remote.file_hash,profile.identity.sha256.c_str(),65);std::copy(original.begin(),original.end(),remote.saved);
            write(process.h,data,&remote,sizeof remote);auto state_check=read_bytes(process.h,data,sizeof remote);require(std::memcmp(state_check.data(),&remote,sizeof remote)==0,"readback","Parameter page read-back differs");auto bytes=code_page(remote);write(process.h,code,bytes.data(),bytes.size());require(read_bytes(process.h,code,page_size)==bytes,"readback","Code page read-back differs");
            DWORD old=0;require(VirtualProtectEx(process.h,reinterpret_cast<LPVOID>(code),page_size,PAGE_EXECUTE_READ,&old),"protect","Cannot make code page RX");require(FlushInstructionCache(process.h,reinterpret_cast<LPCVOID>(code),page_size),"flush","Cannot flush code page");
            our_patch=patch(code);
#ifdef YS8_XP_TESTING
            // Reproduce a slow installation after the initial timestamp was
            // staged, before the first periodic heartbeat is running.
            if(fault==5){fault=0;Sleep(650);}
#endif
            mutate_patch(Bytes(original.begin(),original.end()),our_patch,false);installed=true;begin_heartbeat();return success();
        } catch(const Failure& e) {
            last_error=e.what();if(!installed&&!retained&&process&&allocated_here){if(code)VirtualFreeEx(process.h,reinterpret_cast<LPVOID>(code),0,MEM_RELEASE);if(data)VirtualFreeEx(process.h,reinterpret_cast<LPVOID>(data),0,MEM_RELEASE);code=data=0;}
            if(!installed){release_local();}return failure(e);
        }
    }
};
Session::Session():impl_(std::make_unique<Impl>()){}
Session::~Session(){if(impl_){detach();impl_->release_local();}}
Result Session::attach(std::uint32_t pid) {Profile p{game_path,{5239296,IMAGE_FILE_MACHINE_AMD64,game_hash},0x23b2f9,0x23b2f9,14,0x4f90d0};return impl_->attach_to(pid,p);}
#ifdef YS8_XP_TESTING
Result Session::attach_fixture(std::uint32_t pid,const TestTarget& p){return impl_->attach_to(pid,{p.exact_path,p.identity,p.hook_rva,p.context_rva,p.context_size,p.manager_rva});}
void Session::test_fault(int stage){if(stage==4)impl_->stop_heartbeat();else impl_->fault=stage;}
#endif
Result Session::set_multiplier(float factor) {
    std::lock_guard<std::mutex> guard(impl_->mutex);
    try {require((factor==1.f||factor==2.f||factor==3.f||factor==5.f||factor==10.f),"invalid_multiplier","XP multiplier must be exactly 1, 2, 3, 5 or 10");require(impl_->installed&&impl_->target_alive(),"not_attached","No live attached target");impl_->verify_owned();write(impl_->process.h,impl_->data+offsetof(RemoteState,factor),&factor,4);float check=0;read(impl_->process.h,impl_->data+offsetof(RemoteState,factor),&check,4);require(check==factor,"readback","Speed read-back differs");LONG zero=0;write(impl_->process.h,impl_->data+offsetof(RemoteState,missed),&zero,4);return success();}catch(const Failure& e){impl_->last_error=e.what();return failure(e);}
}
Status Session::status() {
    std::lock_guard<std::mutex> guard(impl_->mutex);Status s;s.attached=impl_->installed;s.target_alive=impl_->target_alive();s.pid=impl_->pid;s.code_address=impl_->code;s.data_address=impl_->data;s.suspend_calls=impl_->suspends;s.resume_calls=impl_->resumes;s.allocations_retained=impl_->retained;s.last_error=impl_->last_error;s.state=!impl_->process?"detached":(s.target_alive?(s.attached?"attached":"unattached"):"target_exited");
    if(s.attached&&s.target_alive)try {impl_->verify_owned();auto r=impl_->remote;LONG seq=0;read(impl_->process.h,impl_->data+offsetof(RemoteState,sequence),&seq,4);s.telemetry_consistent=seq==r.sequence&&(seq&1)==0;s.requested_multiplier=r.factor;s.executions=r.executions;s.manager_object=r.engine;s.raw_reward=r.raw;s.scaled_reward=r.scaled;s.heartbeat_fallback=r.fallback!=0;s.missed_updates=static_cast<DWORD>(r.missed);
        MEMORY_BASIC_INFORMATION m{};VirtualQueryEx(impl_->process.h,reinterpret_cast<LPCVOID>(impl_->code),&m,sizeof m);s.code_protect=m.Protect;VirtualQueryEx(impl_->process.h,reinterpret_cast<LPCVOID>(impl_->data),&m,sizeof m);s.data_protect=m.Protect;
    }catch(const Failure& e){s.state="ownership_error";s.last_error=e.what();}return s;
}
Result Session::detach() {
    std::lock_guard<std::mutex> guard(impl_->mutex);
    try {
        if(!impl_->process){return success();}require(GetCurrentThreadId()==impl_->thread_owner,"wrong_thread","Detach must run on the attaching thread");impl_->stop_heartbeat();
        if(!impl_->target_alive()){impl_->code=impl_->data=0;impl_->release_local();return success();}
        if(!impl_->installed){impl_->release_local();return success();}
        impl_->verify_owned();impl_->neutralize();impl_->mutate_patch(impl_->our_patch,Bytes(original.begin(),original.end()),true);impl_->installed=false;
        bool freed_code=VirtualFreeEx(impl_->process.h,reinterpret_cast<LPVOID>(impl_->code),0,MEM_RELEASE)!=0;
        bool freed_data=VirtualFreeEx(impl_->process.h,reinterpret_cast<LPVOID>(impl_->data),0,MEM_RELEASE)!=0;impl_->retained=!(freed_code&&freed_data);
        if(freed_code){impl_->code=0;}if(freed_data){impl_->data=0;}impl_->release_local();return success();
    }catch(const Failure& e){impl_->last_error=e.what();impl_->retained=(impl_->code!=0||impl_->data!=0);return failure(e);}
}
}
