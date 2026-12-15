"""Blender version gate: the pipeline is pinned to Blender 5.3 (tested with 5.3.1)."""

import sys

import bpy

REQUIRED_MAJOR_MINOR = (5, 3)
TESTED_PATCH = 1
EXIT_WRONG_VERSION = 3


def check():
    """Exits with code 3 on another major/minor version; warns on another patch. Returns "5.3.1"."""
    version = tuple(bpy.app.version)
    text = "%d.%d.%d" % version
    print("BlastLab: Blender %s" % text)
    if version[:2] != REQUIRED_MAJOR_MINOR:
        print("BlastLab: ERROR: Blender %d.%d is required (found %s); FBX output would differ." %
              (REQUIRED_MAJOR_MINOR[0], REQUIRED_MAJOR_MINOR[1], text))
        sys.stdout.flush()
        sys.exit(EXIT_WRONG_VERSION)
    if version[2] != TESTED_PATCH:
        print("BlastLab: WARNING: tested with %d.%d.%d, found %s; check verify_determinism.ps1 against the committed files." %
              (REQUIRED_MAJOR_MINOR[0], REQUIRED_MAJOR_MINOR[1], TESTED_PATCH, text))
    return text
