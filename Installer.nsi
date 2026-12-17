Unicode true
RequestExecutionLevel admin
!include "LogicLib.nsh"
!include "x64.nsh"
!include "MUI2.nsh"
Name "Find Support for Tekla Structures 2024"
OutFile "${OUTPUT}"
InstallDir "$COMMONFILES64\Find Support"
SetCompressor /SOLID lzma
VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=1033 "ProductName" "Find Support for Tekla Structures 2024"
VIAddVersionKey /LANG=1033 "FileDescription" "Find Support installer"
VIAddVersionKey /LANG=1033 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1033 "LegalCopyright" ""
!define MUI_FINISHPAGE_TEXT "Open a model in Tekla Structures 2024 after restarting Tekla. Choose Supplemental Steel > Find Support to open the docked search panel."
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
!define ENTRY "Software\Microsoft\Windows\CurrentVersion\Uninstall\TeklaFindSupport2024"
Var Common
Function .onInit
 SetShellVarContext all
 SetRegView 64
 StrCpy $Common "$APPDATA\Trimble\Tekla Structures\2024.0\Environments\common"
 IfFileExists "$Common\macros\modeling\." found
 MessageBox MB_ICONSTOP|MB_OK "The Tekla Structures 2024 common environment was not found. Install the environment and run setup again." /SD IDOK
 Abort
 found:
FunctionEnd
Section
 SetOutPath "$Common\extensions\Features\FindSupport"
 File "bin\FindSupportFeature.dll"
 !ifdef INTERNAL
 File /oname=locations.json "${INDEXFILE}"
 File /oname=team.json "${TEAMFILE}"
 File "private\team-model.txt"
 !endif
 SetOutPath "$Common\extensions\Features\FindSupport\SharePoint"
 File "bin\SharePoint\WorkbookReader.exe"
 File "bin\SharePoint\Microsoft.Web.WebView2.Core.dll"
 File "bin\SharePoint\Microsoft.Web.WebView2.WinForms.dll"
 File "bin\SharePoint\WebView2Loader.dll"
 File "bin\SharePoint\LICENSE.txt"
 SetOutPath "$Common\macros\modeling"
 File "bin\SupplementalSteelFindSupport.cs"
 File "bin\SupplementalSteelSectionHere.cs"
 File "bin\SupplementalSteelLargerBox.cs"
 File "bin\SupplementalSteelSmallerBox.cs"
 File "bin\SupplementalSteelClearBox.cs"
 SetOutPath "$Common\system\Ribbons\CustomTabs\Modeling"
 File "ribbon\SupplementalSteelFindSupport.xml"
 SetOutPath "$INSTDIR"
 WriteUninstaller "$INSTDIR\Uninstall.exe"
 WriteRegStr HKLM "${ENTRY}" "DisplayName" "Find Support for Tekla Structures 2024"
 WriteRegStr HKLM "${ENTRY}" "DisplayVersion" "${VERSION}"
 WriteRegStr HKLM "${ENTRY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
SectionEnd
Section "Uninstall"
 SetShellVarContext all
 SetRegView 64
 StrCpy $Common "$APPDATA\Trimble\Tekla Structures\2024.0\Environments\common"
 Delete "$Common\system\Ribbons\CustomTabs\Modeling\SupplementalSteelFindSupport.xml"
 !macro RemoveMacro name
 Delete "$Common\macros\modeling\SupplementalSteel${name}.cs"
 !macroend
 !insertmacro RemoveMacro FindSupport
 !insertmacro RemoveMacro SectionHere
 !insertmacro RemoveMacro LargerBox
 !insertmacro RemoveMacro SmallerBox
 !insertmacro RemoveMacro ClearBox
 StrCpy $0 "$Common\extensions\Features\FindSupport"
 Delete "$0\FindSupportFeature.dll"
 Delete "$0\locations.json"
 Delete "$0\team.json"
 Delete "$0\team-model.txt"
 Delete "$0\SharePoint\WorkbookReader.exe"
 Delete "$0\SharePoint\Microsoft.Web.WebView2.Core.dll"
 Delete "$0\SharePoint\Microsoft.Web.WebView2.WinForms.dll"
 Delete "$0\SharePoint\WebView2Loader.dll"
 Delete "$0\SharePoint\LICENSE.txt"
 RMDir "$0\SharePoint"
 RMDir "$0"
 DeleteRegKey HKLM "${ENTRY}"
 Delete "$INSTDIR\Uninstall.exe"
 RMDir "$INSTDIR"
SectionEnd
