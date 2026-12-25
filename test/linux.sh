#!/bin/bash
# Essaie partage-linux.sh et l'appli « Partage » contre un vrai partage, avec un vrai montage.
set -euo pipefail
ici=$(cd "$(dirname "$0")/.." && pwd); f=$HOME/partage-linux.sh; cle=Essai23456789abcdefg; P=$HOME/Partage
ok() { echo "ok : $1"; }; rate() { echo "ÉCHEC : $1"; exit 1; }; vrai() { local q=$1; shift; if "$@"; then ok "$q"; else rate "$q"; fi; }
sudo apt-get update -qq; sudo DEBIAN_FRONTEND=noninteractive apt-get install -y -qq samba smbclient xvfb dbus-x11 imagemagick adwaita-icon-theme desktop-file-utils > /dev/null
sudo modprobe cifs || { sudo apt-get install -y -qq "linux-modules-extra-$(uname -r)" > /dev/null; sudo modprobe cifs; }
# Le même partage que celui de Windows : un compte à part, et lui seul
sudo useradd -M -s /usr/sbin/nologin docks-partage; printf '%s\n%s\n' $cle $cle | sudo smbpasswd -s -a docks-partage > /dev/null
sudo mkdir -p /srv/docks; sudo chown docks-partage /srv/docks; echo bonjour | sudo -u docks-partage tee "/srv/docks/déjà là.txt" > /dev/null
printf '[global]\nserver min protocol = SMB3\nserver signing = mandatory\n[Docks]\npath = /srv/docks\nread only = no\nvalid users = docks-partage\n' | sudo tee /etc/samba/smb.conf > /dev/null; sudo systemctl restart smbd
echo '127.0.0.1 PC-ESSAI.local' | sudo tee -a /etc/hosts > /dev/null; mkdir -p ~/.config ~/.local/share; cp /etc/fstab /tmp/fstab.avant

# Comme Share.ForLinux
python3 - "$ici" "$f" "$cle" <<'P'
import sys
ici, f, cle = sys.argv[1:]
lire = lambda n: open(f"{ici}/src/{n}", encoding="utf-8").read()
open(f, "w", encoding="utf-8").write(lire("partage-linux.sh").replace("@APPLI@", lire("partage-linux.py").rstrip()).replace("@PC@", "PC-ESSAI").replace("@IP@", "127.0.0.1").replace("@CLE@", cle))
P
sh "$f"
vrai "le dossier s'ouvre dans ~/Partage" test "$(cat "$P/déjà là.txt")" = bonjour
echo "de Linux" > "$P/été.txt"; vrai "ce qu'on y met arrive en face" test "$(sudo cat /srv/docks/été.txt)" = "de Linux"; vrai "sans être administrateur" test "$(stat -c %U "$P/été.txt")" = "$USER"
vrai "le mot de passe n'est lisible que par root" test "$(sudo stat -c '%a %U' /etc/docks-partage)" = "600 root"
grep docks-partage -A1 /etc/fstab; grep Partage ~/.config/gtk-3.0/bookmarks
sudo umount "$P"; vrai "débranché, il se rebranche tout seul" test -f "$P/été.txt"
sh "$f"; vrai "relancé, il n'est pas en double" test "$(grep -c '^# docks-partage$' /etc/fstab)" = 1; vrai "un seul favori" test "$(grep -c ' Partage Windows$' ~/.config/gtk-3.0/bookmarks)" = 1

# L'appli, à travers le partage
vrai "l'appli est installée" test -x /usr/local/bin/docks-partage; vrai "et dans le menu" desktop-file-validate /usr/local/share/applications/fr.docks.Partage.desktop
mkdir -p captures /tmp/a; head -c 5000000 /dev/urandom > "/tmp/a/photo d'été.png"
cat > /tmp/voir.sh <<'V'
"$HOME/.local/share/nautilus/scripts/Envoyer vers Windows" "/tmp/a/photo d'été.png" & sleep 8; import -window root captures/linux-appli.png
sudo iptables -I INPUT -p tcp --dport 445 -j DROP; sleep 15; import -window root captures/linux-absent.png; sudo iptables -D INPUT -p tcp --dport 445 -j DROP; sleep 25; import -window root captures/linux-revenu.png; kill %1
V
GSK_RENDERER=cairo timeout 100 xvfb-run -s "-screen 0 700x700x24" dbus-run-session bash /tmp/voir.sh > /tmp/voir.log 2>&1 || true; grep -v "EGL\|dbus\|a11y" /tmp/voir.log || true
vrai "un fichier envoyé arrive entier" sudo cmp "/tmp/a/photo d'été.png" "/srv/docks/photo d'été.png"

vrai "éteint en face : l'appli le dit" test "$(cksum < captures/linux-absent.png)" != "$(cksum < captures/linux-appli.png)"; vrai "et elle se remet seule" test "$(cksum < captures/linux-revenu.png)" != "$(cksum < captures/linux-absent.png)"
sh "$f" --enlever; vrai "tout s'enlève" cmp /tmp/fstab.avant /etc/fstab
for x in /etc/docks-partage /usr/local/bin/docks-partage "$P" "$HOME/.local/share/nautilus/scripts/Envoyer vers Windows"; do vrai "plus de $x" test ! -e "$x"; done; vrai "les fichiers restent en face" sudo test -f /srv/docks/été.txt
sudo smbpasswd -x docks-partage > /dev/null; if sh "$f"; then rate "un refus se voit"; else ok "un refus se voit"; fi; vrai "et ne laisse rien" cmp /tmp/fstab.avant /etc/fstab
