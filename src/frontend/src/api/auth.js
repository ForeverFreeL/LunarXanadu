import http from './http';

export const login = (data) => http.post('/auth/login', data);
export const refresh = (data) => http.post('/auth/refresh', data);
export const logout = () => http.post('/auth/logout');
export const getProfile = () => http.get('/auth/profile');
export const getMenus = () => http.get('/auth/menus');
