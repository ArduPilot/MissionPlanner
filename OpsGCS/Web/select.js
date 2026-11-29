/* OpsGCS dropdowns drawn by the page.
   Mission Planner is DPI-unaware, so Windows stretches its window (125 % and up). WebView2 draws the
   page inside that window, but Chromium places a native <select> list as a separate window in
   unscaled coordinates, so it opened in the wrong place (or off screen). This opens a list drawn in
   the page instead. The real <select> stays: its value, options and change events are unchanged, so
   every other script keeps working, including selects added later. */
(function () {
  'use strict';
  var pop = null, cur = null, active = -1, typed = '', typedAt = 0, openedAt = 0;

  function opts(sel) {
    var out = [];
    Array.prototype.forEach.call(sel.children, function (ch) {
      if (ch.tagName === 'OPTGROUP') {
        out.push({ group: ch.label });
        Array.prototype.forEach.call(ch.children, function (o) { out.push({ o: o }); });
      } else if (ch.tagName === 'OPTION') out.push({ o: ch });
    });
    return out;
  }

  function close(refocus) {
    if (!pop) return;
    pop.remove();
    pop = null;
    var s = cur;
    cur = null;
    if (refocus && s) s.focus({ preventScroll: true });
  }

  function choose(o) {
    var s = cur;
    close(true);
    if (!s || !o || o.disabled) return;
    if (s.value !== o.value) {
      s.value = o.value;
      s.dispatchEvent(new Event('input', { bubbles: true }));
      s.dispatchEvent(new Event('change', { bubbles: true }));
    }
  }

  function items() { return pop ? pop.querySelectorAll('.osel-opt') : []; }

  function setActive(i, scroll) {
    var list = items();
    if (!list.length) return;
    i = Math.max(0, Math.min(list.length - 1, i));
    if (active >= 0 && list[active]) list[active].classList.remove('act');
    active = i;
    list[i].classList.add('act');
    if (scroll) list[i].scrollIntoView({ block: 'nearest' });
  }

  function open(sel) {
    close(false);
    if (sel.disabled) return;
    cur = sel;
    openedAt = Date.now();
    sel.focus({ preventScroll: true });
    pop = document.createElement('div');
    pop.className = 'osel-pop';
    pop.setAttribute('role', 'listbox');
    var html = '', n = 0, sela = -1;
    opts(sel).forEach(function (e) {
      if (e.group != null) { html += '<div class="osel-grp">' + esc(e.group) + '</div>'; return; }
      var o = e.o;
      if (o.hidden) return;
      if (o.selected) sela = n;
      html += '<div class="osel-opt' + (o.selected ? ' sel' : '') + (o.disabled ? ' dis' : '') + '" role="option" data-i="' + o.index + '"' +
        (o.selected ? ' aria-selected="true"' : '') + '>' + esc(o.textContent) + '</div>';
      n++;
    });
    pop.innerHTML = html || '<div class="osel-grp">No options</div>';
    document.body.appendChild(pop);

    // under the select, or above it when there is no room; never off the page
    var r = sel.getBoundingClientRect(), vw = window.innerWidth, vh = window.innerHeight;
    pop.style.minWidth = r.width + 'px';
    var w = pop.offsetWidth, h = Math.min(pop.scrollHeight, 360);
    var below = vh - r.bottom - 8, above = r.top - 8;
    var top = (below >= Math.min(h, 200) || below >= above) ? r.bottom + 2 : Math.max(8, r.top - 2 - Math.min(h, above));
    pop.style.maxHeight = Math.max(120, Math.min(360, top > r.top ? below : above)) + 'px';
    pop.style.top = top + 'px';
    pop.style.left = Math.max(8, Math.min(r.left, vw - w - 8)) + 'px';
    active = -1;
    setActive(sela >= 0 ? sela : 0, true);

    pop.addEventListener('mousedown', function (e) { e.preventDefault(); }); // keep focus on the select
    pop.addEventListener('click', function (e) {
      var d = e.target.closest('.osel-opt');
      if (d && !d.classList.contains('dis')) choose(sel.options[+d.dataset.i]);
    });
    pop.addEventListener('mousemove', function (e) {
      var d = e.target.closest('.osel-opt');
      if (!d) return;
      var list = items();
      for (var i = 0; i < list.length; i++) if (list[i] === d) { if (i !== active) setActive(i, false); break; }
    });
  }

  function esc(s) { return String(s == null ? '' : s).replace(/[&<>"]/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]; }); }

  // the native list must never open: catch the press before the browser does
  document.addEventListener('mousedown', function (e) {
    var s = e.target.closest && e.target.closest('select');
    if (s && !s.multiple && s.size <= 1) {
      e.preventDefault();
      if (cur === s) close(true); else open(s);
      return;
    }
    if (pop && !pop.contains(e.target)) close(false);
  }, true);

  document.addEventListener('keydown', function (e) {
    var s = e.target && e.target.tagName === 'SELECT' ? e.target : null;
    if (pop) {
      var list = items();
      if (e.key === 'Escape') { close(true); }
      else if (e.key === 'ArrowDown') setActive(active + 1, true);
      else if (e.key === 'ArrowUp') setActive(active - 1, true);
      else if (e.key === 'Home') setActive(0, true);
      else if (e.key === 'End') setActive(list.length - 1, true);
      else if (e.key === 'PageDown') setActive(active + 8, true);
      else if (e.key === 'PageUp') setActive(active - 8, true);
      else if (e.key === 'Enter' || e.key === ' ') { if (list[active]) choose(cur.options[+list[active].dataset.i]); }
      else if (e.key === 'Tab') { close(false); return; }
      else if (e.key.length === 1) {
        // type to jump
        var now = Date.now();
        typed = (now - typedAt < 800 ? typed : '') + e.key.toLowerCase();
        typedAt = now;
        for (var i = 0; i < list.length; i++) if (list[i].textContent.toLowerCase().indexOf(typed) === 0) { setActive(i, true); break; }
      } else return;
      e.preventDefault();
      e.stopPropagation();
      return;
    }
    // keys that would open the native list open ours; arrow keys alone still step the value natively
    if (s && !s.multiple && (e.key === 'F4' || (e.altKey && (e.key === 'ArrowDown' || e.key === 'ArrowUp')) || e.key === ' ' || e.key === 'Enter')) {
      e.preventDefault();
      e.stopPropagation();
      open(s);
    }
  }, true);

  window.addEventListener('resize', function () { close(false); });
  // scrolling the page behind an open list closes it (it would float off its select); ignore the
  // scroll that bringing the select into view causes as it opens
  document.addEventListener('scroll', function (e) { if (pop && !pop.contains(e.target) && Date.now() - openedAt > 250) close(false); }, true);
  window.addEventListener('blur', function () { close(false); });
})();
