import { progress } from './ease.js';

// Every Kobo scene puts the device here, so the screen crossfades in place at a cut
export const KOBO_POSITION = { left: '68rem', top: '6.25rem' };
const CROSSFADE = 0.35;

// previous: the last screen of the scene before, faded out over the first frames so the cut does not pop
export function createKobo(parent, { left, top, previous } = {}) {
  const el = document.createElement('div');
  el.className = 'kobo';
  el.style.left = left ?? KOBO_POSITION.left;
  el.style.top = top ?? KOBO_POSITION.top;
  el.innerHTML = '<div class="screen"><div class="content"></div><div class="previous"></div></div>';
  parent.appendChild(el);

  const content = el.querySelector('.content');
  const previousLayer = el.querySelector('.previous');
  if (previous) {
    previousLayer.innerHTML = previous;
  }

  return {
    el,
    screen: el.querySelector('.screen'),
    content,
    crossfadeFromPrevious(t) {
      if (!previous) return;
      const p = progress(t, 0, CROSSFADE);
      previousLayer.style.opacity = String(1 - p);
      previousLayer.style.display = p < 1 ? 'block' : 'none';
      content.style.opacity = String(p);
    },
  };
}

// shelf: { title, covers: [{ file }] }, file is a name in Kavita's config/covers folder
export function shelfHtml(shelf, { empty = false } = {}) {
  return `
    <div class="shelf">
      <div class="title">${escapeHtml(shelf.title)}</div>
      <div class="grid">${shelf.covers.map(c => `<img src="/covers/${c.file}" alt=""${empty ? ' style="visibility:hidden"' : ''}>`).join('')}</div>
    </div>`;
}

export function textPageHtml({ title, paragraphs, percent, endsAtBottom = false }) {
  const body = paragraphs.map(p => p.tag.startsWith('h')
    ? `<h3>${escapeHtml(p.text)}</h3>`
    : `<p>${p.html ?? escapeHtml(p.text)}</p>`).join('');
  return `
    <div class="text-page${endsAtBottom ? ' ends-at-bottom' : ''}">
      <div class="running-head">${escapeHtml(title)}</div>
      <div class="body">${body}</div>
      <div class="progress-line"><div class="track"><div class="fill" style="width:${percent}%"></div></div><span>${percent}%</span></div>
    </div>`;
}

const STAR = '<svg viewBox="0 0 24 24"><path d="M12 2.5l2.9 6.1 6.6.8-4.9 4.6 1.3 6.6L12 17.3l-5.9 3.3 1.3-6.6-4.9-4.6 6.6-.8z"/></svg>';

export function starsHtml(count, filled) {
  return Array.from({ length: count }, (_, i) => `<span class="star${i < filled ? ' on' : ''}">${STAR}</span>`).join('');
}

// tab: 'reviews' or 'related'. book: { cover, title, seriesLine, author, reviewer, reviewMonth, review, related: [{ file }] }
export function bookDetailHtml({ book, tab, rated = 5 }) {
  const tabs = [['synopsis', 'Synopsis'], ['details', 'Details'], ['reviews', 'Reviews'], ['related', 'Related']]
    .map(([id, label]) => `<span class="tab${id === tab ? ' active' : ''}" data-tab="${id}">${label}</span>`).join('');
  return `
    <div class="book-detail">
      <div class="top">
        <img class="cover" src="/covers/${book.cover}" alt="">
        <div class="info">
          <div class="title">${escapeHtml(book.title)}</div>
          <div class="series">${escapeHtml(book.seriesLine)}</div>
          <div class="author">${escapeHtml(book.author)}</div>
          <div class="rate">Rate: <span class="stars">${starsHtml(5, rated)}</span><span class="verdict">I loved it!</span></div>
        </div>
      </div>
      <div class="tabs">${tabs}</div>
      <div class="tab-body reviews"${tab === 'reviews' ? '' : ' style="display:none"'}>
        <div class="review-head">${escapeHtml(book.reviewer)}'s review</div>
        <div class="review-meta">You <span class="dot"></span> ${escapeHtml(book.reviewMonth)} <span class="dot"></span> <span class="stars small">${starsHtml(5, 5)}</span></div>
        <p class="review-body">${escapeHtml(book.review)}</p>
      </div>
      <div class="tab-body related"${tab === 'related' ? '' : ' style="display:none"'}>
        <div class="related-head"><span>People who read this also enjoyed...</span><span class="view-all">View all</span></div>
        <div class="related-grid">${book.related.map(r => `<div class="item"><img src="/covers/${r.file}" alt=""><span>Free</span></div>`).join('')}</div>
      </div>
    </div>`;
}

export function escapeHtml(text) {
  return text.replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]);
}
