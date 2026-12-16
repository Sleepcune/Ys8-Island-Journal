#include "material_editor_path.h"

#include <iostream>

int main() {
    int passed = 0;
    int failed = 0;
    const auto check = [&](bool value, const char* name) {
        if (value) {
            ++passed;
        } else {
            std::cerr << "FAIL: " << name << "\n";
            ++failed;
        }
    };

    check(ys8ui::material_editor_path(
              L"E:\\Ys8\\Ys8DifficultyCandidate.exe") ==
              L"E:\\Ys8\\Ys8MaterialCopyEditor.exe",
          "editor is resolved beside the trainer");
    check(ys8ui::material_editor_path(L"Ys8DifficultyCandidate.exe") ==
              L"Ys8MaterialCopyEditor.exe",
          "bare module names resolve to a sibling name");
    check(ys8ui::material_editor_path(L"C:/Ys8/Ys8DifficultyCandidate.exe") ==
              L"C:/Ys8/Ys8MaterialCopyEditor.exe",
          "forward slash module paths are supported");

    std::cout << "SUMMARY passed=" << passed << " failed=" << failed << "\n";
    return failed == 0 ? 0 : 1;
}
