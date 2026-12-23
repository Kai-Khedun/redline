#!/bin/sh
# Runs when the web container starts. Phones only share their location with a secure (https) page, so this makes a
# self-signed certificate for port 443 if there isn't one yet. It never leaves this container. Phones show a warning
# the first time, because no authority vouches for it: fine on your own Wi-Fi, not for the internet.
set -e
if [ ! -f /etc/nginx/cert/server.crt ]; then
  mkdir -p /etc/nginx/cert
  openssl req -x509 -newkey rsa:2048 -nodes -days 825 -subj "/CN=redline" \
    -addext "subjectAltName=DNS:localhost,IP:127.0.0.1${REDLINE_LAN_IP:+,IP:$REDLINE_LAN_IP}" \
    -keyout /etc/nginx/cert/server.key -out /etc/nginx/cert/server.crt 2>/dev/null
fi
