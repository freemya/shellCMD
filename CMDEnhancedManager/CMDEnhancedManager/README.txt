CMD Enhanced Manager - source package

Target framework: .NET 10 / WPF / Windows x64
Project file: CMDEnhancedManager.csproj

Build on Windows:
  Set-Location "D:\CMDEnhancedManager\CMDEnhancedManager"
  dotnet build ".\CMDEnhancedManager.csproj"

Run:
  Set-Location "D:\CMDEnhancedManager\CMDEnhancedManager"
  dotnet run --no-build

Data is stored independently in the project root:
  data\cmd\history.json
  data\cmd\settings.json

When launched from the standard bin\Debug\net10.0-windows or
bin\Release\net10.0-windows build folders, the program uses the same
project-root data folder for both configurations. If an earlier CMD build
stored data under its output folder, the first launch copies those files
into the project-root data folder when the destination files do not exist.

Restored interface features:
  - Left tabs: task list, history, and scroll controls.
  - History selection opens the selected task's saved command records.
  - Auto-scroll settings for the record list and command output are persisted.
  - Manual scroll-to-latest buttons.
  - Expand/collapse all command records.
  - Dark blue right-click menus with white text and blue hover selection.
  - Command input remains in the bottom panel below the output records.

The command engine uses persistent cmd.exe processes. Each submitted command is written to a temporary .cmd file and invoked using CALL, so working-directory and environment changes persist in that session.

Note: This source package has had XML well-formedness and XAML event-handler presence checks. A Windows .NET 10 WPF build has not been run in this environment. Please run the build command above on the target Windows machine and share the complete output if any errors appear.
