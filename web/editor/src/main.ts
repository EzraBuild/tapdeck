import '@fontsource-variable/geist';
import '@fontsource-variable/geist-mono';
import '@tapdeck/shared/tokens.css';
import '@tapdeck/shared/key.css';
import './editor.css';
import { mount } from 'svelte';
import App from './App.svelte';
import { applyTheme } from './lib/theme';

applyTheme();
const target = document.getElementById('app');
if (!target) throw new Error('Missing #app element');

export default mount(App, { target });
