#pragma once

#include <string>

namespace ys8ui {

inline std::wstring material_editor_path(const std::wstring& module_path) {
    const auto slash = module_path.find_last_of(L"\\/");
    if (slash == std::wstring::npos) {
        return L"Ys8MaterialCopyEditor.exe";
    }
    return module_path.substr(0, slash + 1) + L"Ys8MaterialCopyEditor.exe";
}

}
