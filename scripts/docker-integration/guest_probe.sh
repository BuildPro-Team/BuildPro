# Fixed read-only program for the owned API35 emulator. No cmdline/environ/logs.
P=@PROC@
PKG=com.buildpro.buildpro_mobile
FIRST=com.buildpro.bu
LAST=buildpro_mobile
app_uid=-1
@UID@
case "$app_uid" in ''|*[!0-9]*) app_uid=-1 ;; esac
hz=$(getconf CLK_TCK 2>/dev/null)
case "$hz" in ''|*[!0-9]*) hz=-1 ;; esac
adbd=0; system=0; app=0
read_uid() {
  uid=-1; rss=-1
  if [ -r "$P/$1/status" ]; then
    while read -r key value rest; do
      case "$key" in Uid:) uid=$value ;; VmRSS:) rss=$value ;; esac
    done < "$P/$1/status"
  fi
}
owned() {
  name=; IFS= read -r name < "$P/$1/comm" 2>/dev/null || return 1
  read_uid "$1"
  case "$2" in
    adbd) [ "$name" = adbd ] && { [ "$uid" = 0 ] || [ "$uid" = 2000 ]; } ;;
    system) [ "$name" = system_server ] && [ "$uid" = 1000 ] ;;
    app) [ "$app_uid" -ge 10000 ] && [ "$uid" = "$app_uid" ] &&
         { [ "$name" = "$PKG" ] || [ "$name" = "$FIRST" ] || [ "$name" = "$LAST" ]; } ;;
  esac
}
identity() {
  ident="0,0,?"; cpu=-1
  if [ "$1" -gt 0 ] && owned "$1" "$2"; then
    line=; IFS= read -r line < "$P/$1/stat" 2>/dev/null || return
    # Strip comm, not argv. Kernel numeric fields only; never emit comm.
    line=${line##*) }; set -- $line
    if [ "$#" -ge 20 ]; then
      state=$1; birth=${20}; cpu=$((${12}+${13}))
      ident="$current,$birth,$state"
    fi
  fi
}
n=0
while IFS= read -r request; do
  [ "$request" = S ] || exit 0
  n=$((n+1)); [ "$n" -le 500 ] || exit 0
  owned "$adbd" adbd || adbd=0
  owned "$system" system || system=0
  owned "$app" app || app=0
  if [ "$adbd" = 0 ] || [ "$system" = 0 ] || [ "$app" = 0 ]; then
    da=0; ds=0; dp=0; ca=0; cs=0; cp=0; scanned=0
    for file in "$P"/[0-9]*/comm; do
      scanned=$((scanned+1)); [ "$scanned" -le 1024 ] || break
      id=${file%/comm}; id=${id##*/}
      name=; IFS= read -r name < "$file" 2>/dev/null || continue
      case "$name" in
        adbd) if owned "$id" adbd; then da=$id; ca=$((ca+1)); fi ;;
        system_server) if owned "$id" system; then ds=$id; cs=$((cs+1)); fi ;;
        "$PKG"|"$FIRST"|"$LAST") if owned "$id" app; then dp=$id; cp=$((cp+1)); fi ;;
      esac
    done
    if [ "$scanned" -le 1024 ]; then
      [ "$ca" = 1 ] && adbd=$da
      [ "$cs" = 1 ] && system=$ds
      [ "$cp" = 1 ] && app=$dp
    fi
  fi
  current=$adbd; identity "$adbd" adbd; ai=$ident
  current=$system; identity "$system" system; si=$ident
  current=$app; identity "$app" app; pi=$ident
  boot=-; IFS= read -r boot < "$P/sys/kernel/random/boot_id" 2>/dev/null || boot=-
  up=-; read -r up rest < "$P/uptime" 2>/dev/null || up=-
  mem=-1; swap=-1; oom=-1
  if [ -r "$P/meminfo" ]; then
    while read -r key value rest; do
      case "$key" in MemAvailable:) mem=$value ;; SwapFree:) swap=$value ;; esac
    done < "$P/meminfo"
  fi
  if [ -r "$P/vmstat" ]; then
    while read -r key value rest; do [ "$key" = oom_kill ] && oom=$value; done < "$P/vmstat"
  fi
  helper="0,0,?"; ticks=-1
  line=; if IFS= read -r line < "$P/$$/stat" 2>/dev/null; then
    line=${line##*) }; set -- $line
    if [ "$#" -ge 20 ]; then helper="$$,${20},$1"; ticks=$((${12}+${13})); fi
  fi
  read_uid "$$"
  printf 'G1|%s|%s|%s|%s|%s|%s|%s|%s|%s|%s|%s|%s|%s\n' \
    "$boot" "$up" "$ai" "$si" "$app_uid" "$pi" "$mem" "$swap" "$oom" "$helper" "$ticks" "$rss" "$hz" || exit 0
done 2>/dev/null
