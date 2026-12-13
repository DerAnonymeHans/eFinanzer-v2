import type { Attachment } from 'svelte/attachments';

/**
 * Keeps the header of a table visible at the top of the window while the page scrolls, like `position: sticky` but also
 * works inside a scrolling container
 *
 * @param getTop Distance from the top of the window to stop at, e.g. the height of a sticky top bar
 */
export function stickyTableHeader(getTop: () => number = () => 0): Attachment<HTMLTableSectionElement> {
	return (header) => {
		const table = header.closest('table');
		if (!table) return;

		let frame = 0;
		const update = () => {
			frame = 0;
			const tableRect = table.getBoundingClientRect();
			// Not below the end of the table, it would cover what follows it
			const maxOffset = Math.max(tableRect.height - header.offsetHeight, 0);
			// Whole pixels, fractions can show seams between the rows
			const offset = Math.round(Math.min(Math.max(getTop() - tableRect.top, 0), maxOffset));
			header.style.transform = offset > 0 ? `translateY(${offset}px)` : '';
			// For styles while it is moved, e.g. a shadow
			header.toggleAttribute('data-stuck', offset > 0);
		};
		const scheduleUpdate = () => {
			if (!frame) frame = requestAnimationFrame(update);
		};

		window.addEventListener('scroll', scheduleUpdate, { passive: true });
		window.addEventListener('resize', scheduleUpdate);
		// Rows added or removed change where the table ends
		const observer = new ResizeObserver(scheduleUpdate);
		observer.observe(table);
		update();

		return () => {
			window.removeEventListener('scroll', scheduleUpdate);
			window.removeEventListener('resize', scheduleUpdate);
			observer.disconnect();
			cancelAnimationFrame(frame);
			header.style.transform = '';
			header.removeAttribute('data-stuck');
		};
	};
}
