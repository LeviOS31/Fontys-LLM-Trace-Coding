declare global {
  interface Window {
    APP_CONFIG?: {
      API_URL?: string;
    };
  }
}

const hostname = window.location.hostname;

export const BASE_URL =
  window.APP_CONFIG?.API_URL ||
  import.meta.env.VITE_API_URL ||
  `http://${hostname}:5248`;
