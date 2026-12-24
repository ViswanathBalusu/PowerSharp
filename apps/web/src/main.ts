import { mount } from 'svelte';
import './styles/base.css';
import App from './App.svelte';

const target = document.getElementById('app');
if (target === null) {
  throw new Error('The #app element is missing from index.html.');
}

mount(App, { target });
