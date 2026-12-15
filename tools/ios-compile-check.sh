#!/usr/bin/env bash
# Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
#
# Type-checks the iOS demo (samples/PdfViewerDemo.iOS) on a machine without the iOS workload (Linux): a net10.0 library
# with the demo's code, referencing WinForms-NT's iOS backend (System.Windows.Forms.iOS.dll of the IceTeaGroup.WinForms-NT
# package from nuget.org, lib/net10.0-ios26.0), the iOS reference assembly (Microsoft.iOS.dll from the Microsoft.iOS.Ref package on nuget.org, downloaded
# once into artifacts/ios-ref) and the viewer. No registrar, no AOT, no app bundle: the real build needs macOS.
#
#   tools/ios-compile-check.sh
#
# IOS_REF_PACKAGE and IOS_REF_VERSION choose the reference package (default: the newest Microsoft.iOS.Ref.net10.0_26.2).
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
dotnet="${DOTNET:-dotnet}"
package="${IOS_REF_PACKAGE:-Microsoft.iOS.Ref.net10.0_26.2}"
version="${IOS_REF_VERSION:-}"
cache="$root/artifacts/ios-ref/$package"
if [ ! -f "$cache/Microsoft.iOS.dll" ]; then
  mkdir -p "$cache"
  id="$(echo "$package" | tr '[:upper:]' '[:lower:]')"
  if [ -z "$version" ]; then
    version="$(curl -fsSL "https://api.nuget.org/v3-flatcontainer/$id/index.json" | python3 -c 'import json, sys; print(json.load(sys.stdin)["versions"][-1])')"
  fi
  echo "downloading $package $version"
  curl -fsSL -o "$cache/package.nupkg" "https://api.nuget.org/v3-flatcontainer/$id/$version/$id.$version.nupkg"
  python3 -c 'import sys, zipfile; open(sys.argv[2], "wb").write(zipfile.ZipFile(sys.argv[1]).read("ref/net10.0/Microsoft.iOS.dll"))' \
    "$cache/package.nupkg" "$cache/Microsoft.iOS.dll"
  rm -f "$cache/package.nupkg"
fi

# The IceTeaGroup.WinForms-NT package the viewer is restored with (its folder in the restore of the library).
"$dotnet" restore "$root/src/WinFormsNT.PdfViewer" -v:q -nologo
ios_backend="$(python3 -c 'import json, os, sys
assets = json.load(open(sys.argv[1]))
folder = next(iter(assets["packageFolders"]))
print(next(os.path.join(folder, v["path"], "lib", "net10.0-ios26.0", "System.Windows.Forms.iOS.dll") for k, v in assets["libraries"].items() if k.lower().startswith("iceteagroup.winforms-nt/")))' "$root/src/WinFormsNT.PdfViewer/obj/project.assets.json")"
[ -f "$ios_backend" ] || { echo "ios-compile-check: $ios_backend is missing" >&2; exit 1; }

# Inside the repository (its Directory.Build.props and .targets reference WinForms-NT), under artifacts/.
work="$root/artifacts/ios-compile-check"
mkdir -p "$work"
cat > "$work/IosCompileCheck.csproj" <<PROJ
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Library</OutputType>
    <AssemblyName>PdfViewerDemo.IosCompileCheck</AssemblyName>
    <UsesWinFormsNT>true</UsesWinFormsNT>
    <ImplicitUsings>disable</ImplicitUsings>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <NoWarn>\$(NoWarn);CA1416;CA1418;CA1422;CS1591;CS8600;CS8601;CS8602;CS8603;CS8604;CS8618;CS8625</NoWarn>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$root/samples/PdfViewerDemo.iOS/*.cs" />
    <Compile Include="$root/samples/PdfViewerDemo/DemoForm.cs" />
    <Reference Include="$cache/Microsoft.iOS.dll" />
    <Reference Include="$ios_backend" />
    <ProjectReference Include="$root/src/WinFormsNT.PdfViewer/WinFormsNT.PdfViewer.csproj" />
  </ItemGroup>
</Project>
PROJ
"$dotnet" build "$work/IosCompileCheck.csproj" -v:q -nologo
echo "ios-compile-check: OK"
