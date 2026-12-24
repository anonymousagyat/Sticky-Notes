const { contextBridge, ipcRenderer } = require('electron');

contextBridge.exposeInMainWorld('stickyAPI', {
  getNote: (id) => ipcRenderer.invoke('note:get', id),
  updateNote: (payload) => ipcRenderer.send('note:update', payload),
  createNote: (fromId) => ipcRenderer.send('note:create', fromId),
  deleteNote: (id) => ipcRenderer.send('note:delete', id),
});
