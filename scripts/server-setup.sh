#!/usr/bin/env bash
# Runs on the server, as root: installs Docker if it's missing, loads the app's images and starts the public demo.
# scripts/deploy.ps1 copies this file and everything it needs to the server, then runs it. Safe to run again.
#
#   sudo bash server-setup.sh <site address> [fresh]
#
# "fresh" makes the fictional season again from nothing. Nothing visitors do is ever saved, so nothing is lost.
set -euo pipefail

site="${1:?Which address? For example: sudo bash server-setup.sh redline.example.com}"
fresh="${2:-}"
cd "$(dirname "$0")"

# Below this much memory (kB) the server gets a swap file, so making the season doesn't run out of room.
small_server_kb=1800000
swap_size=2G
# Making the season takes under a minute on a laptop; a small server gets this long (seconds).
start_timeout_s=600

say() { printf '\n== %s\n' "$*"; }

if ! docker compose version >/dev/null 2>&1; then
  say "Installing Docker (from Ubuntu's own packages)"
  export DEBIAN_FRONTEND=noninteractive
  apt-get update -q
  apt-get install -y -q docker.io docker-compose-v2 curl openssl
fi
systemctl enable --now docker

if [ "$(awk '/MemTotal/ {print $2}' /proc/meminfo)" -lt "$small_server_kb" ] && [ -z "$(swapon --show)" ]; then
  say "Small server: adding a $swap_size swap file"
  fallocate -l "$swap_size" /swapfile
  chmod 600 /swapfile
  mkswap /swapfile
  swapon /swapfile
  echo '/swapfile none swap sw 0 0' >> /etc/fstab
fi

# The password and the signing key are made here, once, and never leave the server.
if [ ! -f .env ]; then
  say "Making this server's secrets"
  (umask 077; printf 'POSTGRES_PASSWORD=%s\nREDLINE_JWT_SIGNING_KEY=%s\n' "$(openssl rand -hex 32)" "$(openssl rand -hex 48)" > .env)
fi
sed -i '/^SITE_ADDRESS=/d' .env
echo "SITE_ADDRESS=$site" >> .env

if [ -f images.tar ]; then
  say "Loading the app"
  docker load -i images.tar
  rm images.tar
fi

compose="docker compose -f docker-compose.public.yml"
if [ "$fresh" = "fresh" ]; then
  say "Making the season again"
  $compose down
  docker volume rm -f redline-public_pgdata
fi

say "Starting"
$compose up -d --no-build
docker image prune -f >/dev/null # the previous version's images

for _ in $(seq "$((start_timeout_s / 5))"); do
  if $compose exec -T web wget -q -O /dev/null http://api:8080/health 2>/dev/null; then
    say "Running on this server"
    exit 0
  fi
  sleep 5
done
say "It didn't start in time. The last lines of its log:"
$compose logs --tail 40
exit 1
