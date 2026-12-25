#!/bin/bash
# Startet einen lokalen Dovecot nur für die Tests: IMAP 10143 und POP 10110 unverschlüsselt,
# dazu IMAP 10993 mit einem selbst erstellten Zertifikat, das das Programm ablehnen muss.
# Voraussetzung: Dovecot 2.3 (nicht 2.4), z. B. unter Ubuntu 24.04: apt-get install dovecot-imapd dovecot-pop3d. Aufruf als root: tools/testserver.sh [start|stop]
set -e
dir=${MOSM_TEST_DIR:-/tmp/mosm-dovecot}
if [ "$1" = stop ]; then
  doveadm -c "$dir/dovecot.conf" stop
  exit
fi
mkdir -p "$dir/mail"
id vmail >/dev/null 2>&1 || useradd -r -M vmail
chown vmail "$dir/mail"
chmod 755 "$dir"
openssl req -x509 -newkey rsa:2048 -nodes -days 30 -subj /CN=localhost -keyout "$dir/key.pem" -out "$dir/cert.pem" 2>/dev/null
cat > "$dir/dovecot.conf" <<CONF
base_dir = $dir/run
log_path = $dir/log
protocols = imap pop3
listen = 127.0.0.1
ssl = yes
ssl_cert = <$dir/cert.pem
ssl_key = <$dir/key.pem
disable_plaintext_auth = no
mail_location = maildir:$dir/mail/%u
first_valid_uid = 1
passdb {
  driver = static
  args = password=geheim
}
userdb {
  driver = static
  args = uid=vmail gid=vmail home=$dir/mail/%u
}
service imap-login {
  inet_listener imap {
    port = 10143
  }
  inet_listener imaps {
    port = 10993
  }
}
service pop3-login {
  inet_listener pop3 {
    port = 10110
  }
  inet_listener pop3s {
    port = 0
  }
}
namespace inbox {
  inbox = yes
  mailbox Gesendet {
    special_use = \\Sent
    auto = create
  }
  mailbox Entwürfe {
    special_use = \\Drafts
    auto = create
  }
  mailbox Papierkorb {
    special_use = \\Trash
    auto = create
  }
  mailbox Spam {
    special_use = \\Junk
    auto = create
  }
}
CONF
dovecot -c "$dir/dovecot.conf"
echo "Dovecot läuft. Tests starten mit: MOSM_TEST_SERVER=1 dotnet test"
