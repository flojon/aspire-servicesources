#!/usr/bin/env bash
# Manual smoke test for the 'container' ServiceSource: points DemoAppHost's
# container source at a public image, runs the apphost, and verifies that
# ContainerSource's Aspire-managed container (started via AddContainer(),
# with no host port and Aspire/DCP owning port allocation) actually serves
# traffic on the port Aspire allocated for it. Everything is torn down on exit.
#
# Requires: docker (running).
set -euo pipefail

# traefik/whoami needs no arguments and always answers with identifying text,
# unlike hashicorp/http-echo (which requires a -text CLI flag). ContainerSource
# has no mechanism to pass container args, so the image must work with none.
ECHO_IMAGE="traefik/whoami"
ECHO_TAG="latest"
ECHO_PORT="80"
ECHO_TEXT_MARKER="Hostname:"

# Stand-in address for the services this test resolves to the "url" source. The url source
# registers no resource and nothing ever connects, so this is never dialled; `.invalid` is the
# reserved TLD (RFC 2606) that can never resolve, which says outright that it isn't meant to.
UNUSED_URL="http://unused.invalid"

# The one "url" service something does reach: a container referencing it must receive this URL as a
# literal and be able to fetch it from inside. A public, stable host; the container needs `wget`.
REACHABLE_URL="https://httpbin.org"
URL_CONSUMER_IMAGE="alpine:3.20"

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
apphost_dir="$repo_root/samples/DemoAppHost"
cache_dir="$repo_root/.smoketest-cache"
mkdir -p "$cache_dir"

log() { printf '\n==> %s\n' "$*"; }
fail() { printf '\nFAIL: %s\n' "$*" >&2; exit 1; }

# Once the AppHost has been launched, a failed assertion here usually means the AppHost itself
# exited instead of whatever the assertion was about, and the reason is only in its log. Emit
# the tail on the way out so the cause travels with the failure, rather than sitting in a file
# that a CI runner discards when the job ends.
fail_with_apphost_log() {
  printf '\nFAIL: %s\n' "$*" >&2
  if [[ -s "$cache_dir/apphost.log" ]]; then
    printf '\n--- last 40 lines of apphost.log ---\n' >&2
    tail -n 40 "$cache_dir/apphost.log" >&2
  fi
  exit 1
}

command -v docker >/dev/null 2>&1 || fail "docker is required (and must be running)"
docker info >/dev/null 2>&1 || fail "docker daemon is not reachable"

apphost_pid=""
yaml_backup="$cache_dir/servicesources.yaml.bak"
local_json_backup="$cache_dir/servicesources.local.json.bak"
had_local_json=0

cleanup() {
  log "cleaning up"
  if [[ -n "$apphost_pid" ]] && kill -0 "$apphost_pid" 2>/dev/null; then
    kill "$apphost_pid" 2>/dev/null || true
    wait "$apphost_pid" 2>/dev/null || true
  fi
  # Aspire/DCP doesn't reliably stop containers it started when the apphost is
  # killed rather than shut down cleanly, so sweep any leftover echo containers.
  docker ps -q --filter "ancestor=${ECHO_IMAGE}:${ECHO_TAG}" | xargs -r docker rm -f >/dev/null 2>&1 || true
  for name in urlconsumer urlcallback urlconnstr; do
    docker ps -aq --filter "name=$name" | xargs -r docker rm -f >/dev/null 2>&1 || true
  done

  cp "$yaml_backup" "$apphost_dir/servicesources.yaml"
  if [[ $had_local_json -eq 1 ]]; then
    cp "$local_json_backup" "$apphost_dir/servicesources.local.json"
  else
    rm -f "$apphost_dir/servicesources.local.json"
  fi
  rm -f "$yaml_backup" "$local_json_backup"
}
trap cleanup EXIT

cp "$apphost_dir/servicesources.yaml" "$yaml_backup"
if [[ -f "$apphost_dir/servicesources.local.json" ]]; then
  had_local_json=1
  cp "$apphost_dir/servicesources.local.json" "$local_json_backup"
fi

log "pointing DemoAppHost's container source at ${ECHO_IMAGE}:${ECHO_TAG}"
# This catalog replaces the sample's own, so it has to declare every service DemoAppHost's
# Program.cs calls AddService for: AddService throws on a name the catalog doesn't carry, and
# that surfaces as the AppHost dying at startup rather than as a config error.
#
# Only `orders` is the subject of this test, so only it gets the echo image. `inventory` and
# `payments` resolve to the "url" source, which registers no resource and starts nothing (the
# consumer container below is the one extra thing run, to check what a container is handed),
# keeping the run down to the container being verified — and keeping the sample's real
# entries (a repository clone and a second container image) out of it.
cat > "$apphost_dir/servicesources.yaml" <<EOF
services:
  orders:
    repository: https://github.com/example/orders
    project: SampleService/SampleService.csproj
    container:
      image: ${ECHO_IMAGE}
      port: ${ECHO_PORT}
      defaultTag: ${ECHO_TAG}
  inventory:
    url:
      url: ${REACHABLE_URL}
  payments:
    url:
      url: ${UNUSED_URL}
EOF
cat > "$apphost_dir/servicesources.local.json" <<EOF
{
  "services": {
    "orders": { "source": "container" },
    "inventory": { "source": "url" },
    "payments": { "source": "url" }
  }
}
EOF

log "pre-pulling ${ECHO_IMAGE}:${ECHO_TAG}"
# DCP pulls this image itself when it starts the container, so this is not strictly required.
# It is here because an unauthenticated Docker Hub pull is rate-limited per source IP, which
# shared CI egress reaches routinely: pulling up front, with retries, reports that as its own
# failure instead of as a container that mysteriously never appears, and it warms the local
# cache so DCP's pull is a no-op.
#
# The retries cover a transient network blip, not a Hub 429: that limit is measured in hours,
# so a few seconds of waiting cannot clear it. Docker's own stderr is kept and reported on the
# way out, because it is the only thing that distinguishes the two.
pull_attempts=3
pulled=0
pull_error=""
for attempt in $(seq 1 $pull_attempts); do
  if pull_error="$(docker pull "${ECHO_IMAGE}:${ECHO_TAG}" 2>&1 >/dev/null)"; then
    pulled=1
    break
  fi
  if [[ $attempt -lt $pull_attempts ]]; then
    log "pull attempt ${attempt} of ${pull_attempts} failed, retrying"
    sleep 5
  fi
done
[[ $pulled -eq 1 ]] || fail "could not pull ${ECHO_IMAGE}:${ECHO_TAG} after ${pull_attempts} attempts: ${pull_error}"

log "building DemoAppHost"
dotnet build "$apphost_dir/DemoAppHost.csproj" -v quiet

log "running DemoAppHost"
SERVICESOURCES_DEMO_URL_CONSUMER="$URL_CONSUMER_IMAGE" \
  dotnet run --project "$apphost_dir/DemoAppHost.csproj" --no-build \
  > "$cache_dir/apphost.log" 2>&1 &
apphost_pid=$!

log "waiting for Aspire to start the ${ECHO_IMAGE} container"
container_id=""
for _ in $(seq 1 60); do
  container_id="$(docker ps -q --filter "ancestor=${ECHO_IMAGE}:${ECHO_TAG}" | head -n1 || true)"
  [[ -n "$container_id" ]] && break
  sleep 1
done
[[ -n "$container_id" ]] || fail_with_apphost_log "no ${ECHO_IMAGE}:${ECHO_TAG} container appeared"

log "waiting for the container's port to be published"
host_port=""
for _ in $(seq 1 30); do
  mapping="$(docker port "$container_id" "${ECHO_PORT}/tcp" 2>/dev/null | head -n1 || true)"
  if [[ -n "$mapping" ]]; then
    host_port="${mapping##*:}"
    [[ -n "$host_port" ]] && break
  fi
  sleep 1
done
[[ -n "$host_port" ]] || fail_with_apphost_log "container ${container_id} never published port ${ECHO_PORT}"

log "curling the published port ($host_port)"
# The explicit `|| fail_with_apphost_log` is what makes this report anything at all: under
# `set -e` a bare failing assignment aborts the script on the spot, before the handler runs.
response="$(curl -fsS --retry 10 --retry-delay 1 --retry-connrefused "http://127.0.0.1:$host_port/")" \
  || fail_with_apphost_log "no answer from the published port $host_port"
[[ "$response" == *"$ECHO_TEXT_MARKER"* ]] || fail_with_apphost_log "unexpected response: '$response'"

log "PASS: ContainerSource served traffic from the Aspire-managed container correctly"

log "waiting for the container that references the 'url' service"
consumer_id=""
for _ in $(seq 1 90); do
  consumer_id="$(docker ps -q --filter "name=urlconsumer" | head -n1 || true)"
  [[ -n "$consumer_id" ]] && break
  sleep 1
done
[[ -n "$consumer_id" ]] || fail_with_apphost_log "the container referencing a 'url' service never started"

log "checking the URL arrived as a literal"
consumer_env="$(docker inspect --format '{{range .Config.Env}}{{println .}}{{end}}' "$consumer_id")"
[[ "$consumer_env" == *"services__inventory__https__0=${REACHABLE_URL}"* ]] \
  || fail_with_apphost_log "services__inventory__https__0 was not ${REACHABLE_URL}: $consumer_env"
[[ "$consumer_env" == *"INVENTORY_HTTPS=${REACHABLE_URL}"* ]] \
  || fail_with_apphost_log "INVENTORY_HTTPS was not ${REACHABLE_URL}: $consumer_env"

log "fetching the URL from inside the container"
docker exec "$consumer_id" wget -q -O - "${REACHABLE_URL}/get" | grep -q '"url"' \
  || fail_with_apphost_log "the container could not fetch ${REACHABLE_URL} from inside"

log "PASS: a container referencing a 'url' service was handed the URL and could reach it"

# The two forms that leave no annotation naming the service: an opaque WithEnvironment callback, and a
# connection string built from the service's endpoint. Each container must start and receive the URL.
wait_for_container() {
  local name="$1" id=""
  for _ in $(seq 1 60); do
    id="$(docker ps -q --filter "name=$name" | head -n1 || true)"
    [[ -n "$id" ]] && break
    sleep 1
  done
  printf '%s' "$id"
}

log "checking the container that sets the URL in an opaque callback"
callback_id="$(wait_for_container urlcallback)"
[[ -n "$callback_id" ]] || fail_with_apphost_log "the container using an opaque callback never started"
callback_env="$(docker inspect --format '{{range .Config.Env}}{{println .}}{{end}}' "$callback_id")"
[[ "$callback_env" == *"INVENTORY_URL=${REACHABLE_URL}"* ]] \
  || fail_with_apphost_log "INVENTORY_URL was not ${REACHABLE_URL}: $callback_env"

log "checking the container that references a connection string built from the URL"
connstr_id="$(wait_for_container urlconnstr)"
[[ -n "$connstr_id" ]] || fail_with_apphost_log "the container referencing a connection string never started"
connstr_env="$(docker inspect --format '{{range .Config.Env}}{{println .}}{{end}}' "$connstr_id")"
[[ "$connstr_env" == *"ConnectionStrings__inventorycs=Endpoint=${REACHABLE_URL};Key=x"* ]] \
  || fail_with_apphost_log "ConnectionStrings__inventorycs did not carry ${REACHABLE_URL}: $connstr_env"

log "PASS: an opaque callback and a connection string both handed the container the URL"
