"""Finder layout for dmgbuild. Run from the project root."""
import os

format = "UDZO"
files = [os.path.abspath("dist/Notch.app")]
symlinks = {"Applications": "/Applications"}
icon = os.path.abspath("assets/installer/Notch.icns")
background = os.path.abspath("assets/installer/install.png")
window_rect = ((240, 160), (600, 360))
icon_size = 100
text_size = 14
icon_locations = {"Notch.app": (150, 216), "Applications": (450, 216)}
