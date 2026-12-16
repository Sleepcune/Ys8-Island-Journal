#include "material_core.h"
#include <cwchar>
#include <iostream>
int wmain(int argc,wchar_t** argv){
 if(argc!=3&&argc!=4&&argc!=5)return 2;
 material::Bytes in,out;material::Rows rows{};std::wstring e;
 if(!material::load_file(argv[1],in,e)||!material::parse(in,rows,e)){std::wcerr<<e<<L"\n";return 3;}
 material::Quantities values{};
 for(std::size_t i=0;i<rows.size();++i){
  values[i]=argc==3&&rows[i].editable?material::maximum_quantity(rows[i]):rows[i].quantity;
 }
 if(argc==4&&std::wstring(argv[3])!=L"--unchanged")return 2;
 if(argc==5){wchar_t* end=nullptr;const long index=std::wcstol(argv[3],&end,10);if(!end||*end||index<0||static_cast<std::size_t>(index)>=rows.size())return 2;const long value=std::wcstol(argv[4],&end,10);if(!end||*end||value<-10000||value>10000)return 2;values[static_cast<std::size_t>(index)]=static_cast<int>(value);}
 if(!material::edit_copy(in,values,out,e)||!material::write_new(argv[2],out,e)){std::wcerr<<e<<L"\n";return 4;}
 std::cout<<"Generated and verified private copy; source opened read-only.\n";return 0;
}
