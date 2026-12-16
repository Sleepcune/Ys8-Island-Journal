#include "xp_protocol.h"
#include <string>
#include <cstring>
extern "C" { void* xp_manager=nullptr; }
int wmain(int argc,wchar_t** argv){
 if(argc!=2){return 2;}
 std::wstring name=argv[1];
 HANDLE m=OpenFileMappingW(FILE_MAP_ALL_ACCESS,FALSE,name.c_str());
 HANDLE req=OpenEventW(SYNCHRONIZE,FALSE,(name+L"-req").c_str());
 HANDLE res=OpenEventW(EVENT_MODIFY_STATE,FALSE,(name+L"-res").c_str());
 if(!m||!req||!res){return 3;}
 auto* s=static_cast<Shared*>(MapViewOfFile(m,FILE_MAP_ALL_ACCESS,0,0,sizeof(Shared)));if(!s)return 4;
 int manager=11,other=22;unsigned char record[64]{};xp_manager=&manager;
 s->pid=GetCurrentProcessId();s->module=reinterpret_cast<std::uint64_t>(GetModuleHandleW(nullptr));s->hook=reinterpret_cast<std::uint64_t>(xp_patch);s->global=reinterpret_cast<std::uint64_t>(&xp_manager);SetEvent(res);
 while(WaitForSingleObject(req,15000)==WAIT_OBJECT_0){LONG cmd=InterlockedExchange(&s->command,0);if(cmd==2)break;
  if(cmd==1){std::memcpy(record+40,&s->bits,4);xp_manager=s->manager_mode==2?nullptr:&manager;xp_checked(s->manager_mode==1?&other:&manager,record,&s->result,s->recipient);std::memcpy(&s->record_after,record+40,4);}SetEvent(res);
 }
 UnmapViewOfFile(s);CloseHandle(req);CloseHandle(res);CloseHandle(m);return 0;
}
