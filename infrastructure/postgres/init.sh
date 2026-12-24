#!/bin/bash
set -e

create_database() {
    local db_name=$1
    local db_user=$2
    local db_password=$3

    psql -v ON_ERROR_STOP=1 \
        --username "$POSTGRES_USER" \
        --dbname postgres \
        -v db_name="$db_name" \
        -v db_user="$db_user" \
        -v db_password="$db_password" <<'SQL'

CREATE USER :"db_user" WITH PASSWORD :'db_password';

CREATE DATABASE :"db_name" OWNER :"db_user";

REVOKE CONNECT ON DATABASE :"db_name" FROM PUBLIC;

SQL
}

create_database auth_db auth_user "$AUTH_DB_PASSWORD"
create_database event_db event_user "$EVENT_DB_PASSWORD"
create_database booking_db booking_user "$BOOKING_DB_PASSWORD"
create_database payment_db payment_user "$PAYMENT_DB_PASSWORD"