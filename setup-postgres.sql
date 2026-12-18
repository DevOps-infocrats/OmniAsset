-- Optional manual PostgreSQL setup script for pgAdmin / psql
-- Run as superuser (e.g. postgres)
SELECT 'CREATE DATABASE omniasset'
WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'omniasset')\gexec
