#!/bin/sh
# Relie ce PC Linux au dossier partagé de @PC@. À lancer une seule fois : sh partage-linux.sh
# Pour tout enlever : sh partage-linux.sh --enlever
set -eu
[ "$(id -u)" = 0 ] || exec sudo sh "$0" "$@"

pc='@PC@'; ip='@IP@'; cle='@CLE@'
user=${SUDO_USER:-root}; home=$(getent passwd "$user" | cut -d: -f6)
acces=/etc/docks-partage; marque='# docks-partage'

unite() { systemd-escape -p --suffix="$2" "$1"; }
avec_systemd() { [ -d /run/systemd/system ]; }
favori="$home/.config/gtk-3.0/bookmarks"; clic="$home/.local/share/nautilus/scripts/Envoyer vers Windows"
appli=/usr/local/bin/docks-partage; menu=/usr/local/share/applications/fr.docks.Partage.desktop

# Ce qu'un passage précédent a installé
enlever() {
    rm -f "$appli" "$menu" "$clic"
    ancien=$(awk -v m="$marque" '$0 == m { getline; print $2; exit }' /etc/fstab | sed 's/\\040/ /g')
    [ -n "$ancien" ] || return 0
    if avec_systemd; then systemctl stop "$(unite "$ancien" automount)" "$(unite "$ancien" mount)" 2>/dev/null || true; fi
    umount -l "$ancien" 2>/dev/null || true
    cp /etc/fstab /etc/fstab.avant-docks
    awk -v m="$marque" '$0 == m { getline; next } { print }' /etc/fstab.avant-docks > /etc/fstab
    rm -f "$acces"; rmdir "$ancien" 2>/dev/null || true
    if [ -f "$favori" ]; then sed -i '/ Partage Windows$/d' "$favori"; fi
    if avec_systemd; then systemctl daemon-reload; fi
}
enlever
if [ "${1:-}" = --enlever ]; then echo "C'est enlevé."; exit 0; fi

if ! command -v mount.cifs >/dev/null 2>&1; then
    echo "Installation de cifs-utils…"
    if command -v apt-get >/dev/null 2>&1; then apt-get update -qq || true; apt-get install -y -qq cifs-utils
    elif command -v dnf >/dev/null 2>&1; then dnf install -y -q cifs-utils
    elif command -v pacman >/dev/null 2>&1; then pacman -S --noconfirm --needed cifs-utils
    elif command -v zypper >/dev/null 2>&1; then zypper -n install cifs-utils
    else echo "Installe d'abord le paquet cifs-utils, puis relance ce fichier."; exit 1; fi
fi

# Le nom du PC de préférence : son adresse peut changer
adresse() { getent ahostsv4 "$1" 2>/dev/null | awk '{ print $1; exit }'; }
if [ -n "$(adresse "$pc.local")" ]; then hote="$pc.local"
elif [ "$(adresse "$pc")" = "$ip" ]; then hote="$pc"
else hote="$ip"; fi

point="$home/Partage"
if [ -d "$point" ] && [ -n "$(ls -A "$point")" ]; then point="$home/Partage Windows"; fi
mkdir -p "$point"
(umask 077; printf 'username=docks-partage\npassword=%s\n' "$cle" > "$acces")
options="credentials=$acces,uid=$(id -u "$user"),gid=$(id -g "$user"),file_mode=0664,dir_mode=0775,iocharset=utf8,soft,echo_interval=10"

# D'abord un vrai essai : rien n'est gardé s'il échoue
if ! dit=$(mount -t cifs "//$hote/Docks" "$point" -o "$options" 2>&1); then
    rm -f "$acces"; rmdir "$point" 2>/dev/null || true
    case "$dit" in *'error(13)'*) echo "Mot de passe refusé : refais « Fichier pour Linux » dans le dock, puis lance le nouveau."; exit 1;; esac
    echo "$dit"; echo "Le PC Windows ne répond pas. Vérifie qu'il est allumé, sur le même réseau, et que ce réseau est « Privé » dans Windows."; exit 1
fi
umount "$point"

ligne=$(printf '%s' "$point" | sed 's/ /\\040/g')
options="$options,nofail,_netdev"
if avec_systemd; then options="$options,noauto,x-systemd.automount,x-systemd.mount-timeout=15,x-systemd.idle-timeout=60"; fi
[ -z "$(tail -c1 /etc/fstab)" ] || echo >> /etc/fstab
printf '%s\n%s\n' "$marque" "//$hote/Docks $ligne cifs $options 0 0" >> /etc/fstab
if avec_systemd; then systemctl daemon-reload; systemctl start "$(unite "$point" automount)"; else mount "$point"; fi
ls "$point" >/dev/null

# L'appli « Partage », et « Scripts › Envoyer vers Windows » au clic droit dans Fichiers
voit_gtk() { python3 -c 'import gi; gi.require_version("Gtk", "4.0"); gi.require_version("Adw", "1")' 2>/dev/null; }
if ! voit_gtk && command -v apt-get >/dev/null 2>&1; then apt-get install -y -qq python3-gi gir1.2-gtk-4.0 gir1.2-adw-1 || true; fi
if voit_gtk; then
    mkdir -p /usr/local/bin /usr/local/share/applications
    sed "s|@DOSSIER@|$point|; s|@HOTE@|$hote|" > "$appli" <<'FIN_APPLI'
@APPLI@
FIN_APPLI
    chmod 755 "$appli"
    printf '[Desktop Entry]\nType=Application\nName=Partage\nComment=Le dossier commun avec %s\nExec=%s %%F\nIcon=folder-remote\nCategories=Utility;\nStartupNotify=true\n' "$pc" "$appli" > "$menu"
    if [ -d "$home/.local/share" ]; then
        for d in "$home/.local/share/nautilus" "$home/.local/share/nautilus/scripts"; do [ -d "$d" ] || install -d -o "$user" -g "$(id -g "$user")" "$d"; done
        printf '#!/bin/sh\nexec %s "$@"\n' "$appli" > "$clic"; chmod 755 "$clic"; chown "$user:$(id -g "$user")" "$clic"
    fi
fi

# Dans la barre de gauche du gestionnaire de fichiers
if [ -d "$home/.config" ]; then
    [ -d "$home/.config/gtk-3.0" ] || install -d -o "$user" -g "$(id -g "$user")" "$home/.config/gtk-3.0"
    printf 'file://%s Partage Windows\n' "$(printf '%s' "$point" | sed 's/ /%20/g')" >> "$favori"; chown "$user:$(id -g "$user")" "$favori"
fi
echo "C'est prêt : le dossier partagé est dans $point"
