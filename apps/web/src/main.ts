import { mount } from 'svelte';
import './styles/base.css';
import App from './App.svelte';
import { setLanguage } from './lib/i18n/t';

const target = document.getElementById('app');
if (target === null) {
  throw new Error('The #app element is missing from index.html.');
}

setLanguage(document.documentElement);
mount(App, { target });
