// node capture.mjs --release <folder> home, after node login.mjs --release <folder> <account>
export default {
  // A test user restricted to Teen or below, so no frame shows an adult title or cover
  account: 'trailer-reader',
  async run({ goto, settle, snap }) {
    await goto('/home');
    await settle(1500);
    await snap('home');
  },
};
