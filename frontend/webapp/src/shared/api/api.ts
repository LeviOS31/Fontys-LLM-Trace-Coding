const hostname = window.location.hostname;

export const BASE_URL =
  (window as any).APP_CONFIG?.API_URL ||
  import.meta.env.VITE_API_URL ||
  `http://${hostname}:5248`;