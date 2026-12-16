#pragma once
#include <filesystem>
namespace ys8local {
inline std::filesystem::path root(){
    wchar_t file[32768]{};
    const DWORD n=GetModuleFileNameW(nullptr,file,32768);
    if(!n||n>=32768)return {};
    return std::filesystem::path(file).parent_path().parent_path();
}
inline const wchar_t* executable(){
    static const std::wstring path=[](){auto dir=root();return dir.empty()?std::wstring():(dir/L"ys8.exe").wstring();}();
    return path.c_str();
}
}
