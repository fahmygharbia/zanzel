#!/usr/bin/env python3
"""Generates the WiX source for the Zanzel MSI from a payload folder.

Build it with wixl (msitools), which runs on Linux and Windows (MSYS2):
    wixl -a x64 -o release/Zanzel-1.0.0-x64.msi installer/Zanzel.wxs
The file is WiX v3 syntax, which is also what WiX 3.14 reads on Windows. Newer WiX
tooling (v4 and later) cannot build an MSI on Linux at all: it calls the Windows
installer API (msi.dll) to read file versions.

Payload layout (created by scripts/package.sh):
    payload/app/         Zanzel.Api.exe, app.ico, wwwroot
    payload/extension/   the Chrome/Edge extension
    payload/docs/        README, TESTED, LICENSE, install script, screenshot

Component GUIDs come from the relative path, so a rebuild keeps them stable and an
upgrade replaces files instead of duplicating them.
"""
import hashlib
import os
import sys

VERSION = "1.0.0"
MANUFACTURER = "Fahmy Gharbia"
UPGRADE_CODE = "B3E1C1B4-6C0E-4C6F-9A3B-1F2D3E4A5B60"
ICON_ID = "ZanzelIcon"

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PAYLOAD = os.path.join(ROOT, "release", "payload")
OUT = os.path.join(ROOT, "installer", "Zanzel.wxs")


def guid_for(text):
    digest = hashlib.sha1(text.replace(os.sep, "/").encode()).hexdigest().upper()
    return f"{digest[0:8]}-{digest[8:12]}-{digest[12:16]}-{digest[16:20]}-{digest[20:32]}"


def esc(text):
    return (text.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")
            .replace('"', "&quot;"))


def collect(folder):
    items = []
    for base, _dirs, files in os.walk(folder):
        for name in sorted(files):
            absolute = os.path.join(base, name)
            items.append((os.path.relpath(absolute, folder).replace("/", "\\"), absolute))
    return sorted(items)


# directory id per payload sub-folder, keyed by the path inside the payload
DIR_IDS = {
    "app": "APPDIR",
    "app\\wwwroot": "WWWROOT",
    "app\\bin": "BINDIR",
    "extension": "EXTDIR",
    "extension\\_locales": "EXTLOCALES",
    "extension\\_locales\\ar": "EXTLOCALESAR",
    "extension\\_locales\\en": "EXTLOCALESEN",
    "extension\\_locales\\es": "EXTLOCALESES",
    "extension\\_locales\\fr": "EXTLOCALESFR",
    "extension\\icons": "EXTICONS",
    "docs": "DOCSDIR",
}

# directories to declare, in parent-before-child order
DIR_TREE = [
    ("APPDIR", "app", "INSTALLFOLDER"),
    ("WWWROOT", "wwwroot", "APPDIR"),
    ("BINDIR", "bin", "APPDIR"),
    ("EXTDIR", "extension", "INSTALLFOLDER"),
    ("EXTLOCALES", "_locales", "EXTDIR"),
    ("EXTLOCALESAR", "ar", "EXTLOCALES"),
    ("EXTLOCALESEN", "en", "EXTLOCALES"),
    ("EXTLOCALESES", "es", "EXTLOCALES"),
    ("EXTLOCALESFR", "fr", "EXTLOCALES"),
    ("EXTICONS", "icons", "EXTDIR"),
    ("DOCSDIR", "docs", "INSTALLFOLDER"),
]


def main():
    if not os.path.isdir(PAYLOAD):
        print("payload folder missing:", PAYLOAD)
        return 1

    files = collect(PAYLOAD)
    if not files:
        print("payload is empty")
        return 1

    exe_rel = next((rel for rel, _ in files if rel.lower().endswith("zanzel.api.exe")), None)
    if exe_rel is None:
        print("Zanzel.Api.exe is missing from the payload")
        return 1
    icon_rel = next((rel for rel, _ in files if rel.lower().endswith("app.ico")), None)
    if icon_rel is None:
        print("app.ico is missing from the payload")
        return 1

    present_dirs = set()
    for rel, _ in files:
        parts = rel.split("\\")[:-1]
        for i in range(1, len(parts) + 1):
            present_dirs.add("\\".join(parts[:i]))

    out = ['<?xml version="1.0" encoding="utf-8"?>',
           '<Wix xmlns="http://schemas.microsoft.com/wix/2006/wi">',
           f'  <Product Id="*" Name="Zanzel" Language="1033" Version="{VERSION}"',
           f'           Manufacturer="{MANUFACTURER}" UpgradeCode="{UPGRADE_CODE}">',
           f'    <Package Id="*" Description="Zanzel - download anything from any public link, organized by type."',
           f'             Manufacturer="{MANUFACTURER}" Comments="Zanzel {VERSION} (x64)"',
           f'             InstallerVersion="500" Compressed="yes" InstallScope="perMachine" />',
           f'    <Icon Id="{ICON_ID}" SourceFile="{esc(os.path.relpath(os.path.join(PAYLOAD, icon_rel.replace(chr(92), os.sep)), os.path.dirname(OUT)))}" />',
           f'    <Property Id="ARPPRODUCTICON" Value="{ICON_ID}" />',
           '    <Property Id="ARPNOMODIFY" Value="1" />',
           '    <Property Id="ARPNOREPAIR" Value="1" />',
           '    <MajorUpgrade DowngradeErrorMessage="A newer version of Zanzel is already installed." />',
           '    <Media Id="1" Cabinet="Zanzel.cab" EmbedCab="yes" />']

    per_dir = {}
    for rel, absolute in files:
        parent_path = "\\".join(rel.split("\\")[:-1])
        directory = DIR_IDS.get(parent_path, "INSTALLFOLDER") if parent_path else "INSTALLFOLDER"
        per_dir.setdefault(directory, []).append((rel, absolute))

    def component_xml(rel, absolute, indent):
        name = rel.split("\\")[-1]
        cid = "c" + hashlib.sha1(rel.encode()).hexdigest()[:24]
        source = esc(os.path.relpath(absolute, os.path.dirname(OUT)))
        pad = " " * indent
        return [
            f'{pad}<Component Id="{cid}" Guid="{guid_for(rel)}">',
            f'{pad}  <File Id="f{hashlib.sha1(rel.encode()).hexdigest()[:24]}" Source="{source}" Name="{esc(name)}" KeyPath="yes" />',
            f'{pad}</Component>',
        ]

    target = '[APPDIR]' + exe_rel.split("\\")[-1]

    def shortcut_xml(component_id, shortcut_id, registry_name, indent):
        pad = " " * indent
        return [
            f'{pad}<Component Id="{component_id}" Guid="{guid_for(component_id)}">',
            f'{pad}  <Shortcut Id="{shortcut_id}" Name="Zanzel" Description="Download anything from any public link"',
            f'{pad}            Target="{target}" WorkingDirectory="APPDIR" Icon="{ICON_ID}" />',
            f'{pad}  <RegistryValue Root="HKCU" Key="Software\\Zanzel" Name="{registry_name}" Type="integer" Value="1" KeyPath="yes" />',
            f'{pad}</Component>',
        ]

    tree = {}
    for dir_id, name, parent in DIR_TREE:
        tree.setdefault(parent, []).append((dir_id, name))

    def emit_dir(dir_id, name, indent):
        pad = " " * indent
        out.append(f'{pad}<Directory Id="{dir_id}" Name="{esc(name)}">')
        for rel, absolute in per_dir.get(dir_id, []):
            out.extend(component_xml(rel, absolute, indent + 2))
        for child_id, child_name in tree.get(dir_id, []):
            emit_dir(child_id, child_name, indent + 2)
        out.append(f'{pad}</Directory>')

    out.append('    <Directory Id="TARGETDIR" Name="SourceDir">')
    out.append('      <Directory Id="ProgramFiles64Folder">')
    out.append('        <Directory Id="INSTALLFOLDER" Name="Zanzel">')
    for rel, absolute in per_dir.get("INSTALLFOLDER", []):
        out.extend(component_xml(rel, absolute, 10))
    for child_id, child_name in tree.get("INSTALLFOLDER", []):
        emit_dir(child_id, child_name, 10)
    out.append('        </Directory>')
    out.append('      </Directory>')
    out.append('      <Directory Id="ProgramMenuFolder">')
    out.append('        <Directory Id="MENUFOLDER" Name="Zanzel">')
    out.extend(shortcut_xml("MenuShortcut", "MenuShortcutLink", "StartMenuShortcut", 10))
    out.append('        </Directory>')
    out.append('      </Directory>')
    out.append('      <Directory Id="DesktopFolder">')
    out.extend(shortcut_xml("DesktopShortcut", "DesktopShortcutLink", "DesktopShortcut", 8))
    out.append('      </Directory>')
    out.append('    </Directory>')

    out.append('    <Feature Id="Main" Title="Zanzel" Level="1" Display="expand">')
    for rel, _ in files:
        out.append(f'      <ComponentRef Id="c{hashlib.sha1(rel.encode()).hexdigest()[:24]}" />')
    out.append('      <ComponentRef Id="DesktopShortcut" />')
    out.append('      <ComponentRef Id="MenuShortcut" />')
    out.append('    </Feature>')
    out.append('  </Product>')
    out.append('</Wix>')

    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8") as handle:
        handle.write("\n".join(out) + "\n")

    print(f"wrote {OUT}")
    print(f"  {len(files)} files, {len(files) + 2} components (2 of them shortcuts)")
    print(f"  exe: {exe_rel}   icon: {icon_rel}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
