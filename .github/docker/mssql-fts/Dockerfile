# SQL Server 2025 (Developer edition) + Full-Text Search for the CI `backend-integration` job
# (D-020, TESTING §3). Not used in production.
#
# The official image installs SQL Server from a tarball, so dpkg does not know about it and
# `mssql-server-fts` would pull `mssql-server` in as a dependency anyway. Both packages are
# therefore installed explicitly, at the same version, from Microsoft's SQL Server 2025 apt
# repository for the image's Ubuntu release (2025-latest is Ubuntu 24.04 "noble").
FROM mcr.microsoft.com/mssql/server:2025-latest

USER root

RUN set -eux; \
    wget -qO /usr/share/keyrings/microsoft-mssql.asc https://packages.microsoft.com/keys/microsoft.asc; \
    echo "deb [arch=amd64 signed-by=/usr/share/keyrings/microsoft-mssql.asc] https://packages.microsoft.com/ubuntu/24.04/mssql-server-2025 noble main" \
        > /etc/apt/sources.list.d/mssql-server-2025.list; \
    . /etc/os-release; test "${VERSION_CODENAME}" = noble; \
    apt-get update; \
    version="$(apt-cache policy mssql-server-fts | awk '/Candidate:/ { print $2 }')"; \
    test -n "$version" && test "$version" != "(none)"; \
    DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
        "mssql-server=${version}" "mssql-server-fts=${version}"; \
    apt-get clean; \
    rm -rf /var/lib/apt/lists/*

USER mssql
