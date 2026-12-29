import http from './http';

export const getForms = (params) => http.get('/system/forms', { params });
export const getEnabledForms = () => http.get('/system/forms/enabled');
export const getForm = (id) => http.get(`/system/forms/${id}`);
export const createForm = (data) => http.post('/system/forms', data);
export const updateForm = (id, data) => http.put(`/system/forms/${id}`, data);
export const deleteForm = (id) => http.delete(`/system/forms/${id}`);
export const submitFormData = (id, data) => http.post(`/system/forms/${id}/data`, { data });
export const updateFormData = (id, data) => http.put(`/system/forms/data/${id}`, { data });
export const deleteFormData = (id) => http.delete(`/system/forms/data/${id}`);
export const exportFormData = (params) => http.get('/system/forms/data/export', { params, responseType: 'blob' });
export const getFormDataList = (params) => http.get('/system/forms/data', { params });
