import { defineConfig } from 'vite';
// The recognition worker is a module worker in dev and build alike.
export default defineConfig({ base: '/hand/', build: { target: 'es2022' }, worker: { format: 'es' } });
