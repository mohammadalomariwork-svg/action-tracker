// DEMO-1: the demo run (`npm run start:demo`, http://localhost:4390) against the API's
// Demo environment (http://localhost:5390, database KUmmandDemo). Sign-in with
// Microsoft is not offered there: the demo signs in demo accounts only.
export const environment = {
  production: false,
  apiBaseUrl: 'http://localhost:5390/api',
  apiUrl: 'http://localhost:5390/api',
  msalConfig: {
    auth: {
      clientId: '00000000-0000-0000-0000-000000000000',
      authority: 'https://login.microsoftonline.com/common',
      redirectUri: 'http://localhost:4390/auth_fallback',
      postLogoutRedirectUri: 'http://localhost:4390/dashboards',
    },
    cache: {
      cacheLocation: 'sessionStorage',
      storeAuthStateInCookie: false,
    },
  },
  msalScopes: [] as string[],
};
