#!/bin/sh
set -eu

# Generates /config.js from environment variables every time the container starts
cat > /usr/share/nginx/html/config.js <<EOF
window.__ENV__ = {
  VITE_API_URL: "${VITE_API_URL:-}"
};
EOF

echo "Generated config.js with VITE_API_URL=${VITE_API_URL:-<empty>}"