<script lang="ts">
	interface Props {
		/** Current width of the column in px */
		width: number;
		min: number;
		max: number;
		/** Width a double click returns to */
		defaultWidth: number;
		/** Names the column for screen readers, e.g. "Beschreibung" */
		label: string;
		/** The edge of the header cell the handle is on, the column grows towards it */
		edge: 'left' | 'right';
		onResize: (width: number) => void;
	}

	let { width, min, max, defaultWidth, label, edge, onResize }: Props = $props();

	/** Moving the left edge to the left makes the column wider, moving the right edge to the right too */
	const direction = $derived(edge === 'left' ? -1 : 1);

	/** Steps of the arrow keys */
	const KEY_STEP = 16;

	let start: { x: number; width: number } | undefined;

	function handlePointerDown(event: PointerEvent) {
		if (event.button !== 0) return;
		event.preventDefault();
		// Keeps receiving the moves when the pointer leaves the handle
		(event.currentTarget as HTMLElement).setPointerCapture(event.pointerId);
		start = { x: event.clientX, width };
	}

	function handlePointerMove(event: PointerEvent) {
		if (start) onResize(start.width + direction * (event.clientX - start.x));
	}

	function handlePointerUp() {
		start = undefined;
	}

	function handleKeydown(event: KeyboardEvent) {
		const widths: Record<string, number> = {
			// The arrows move the edge, like dragging it
			ArrowLeft: width - direction * KEY_STEP,
			ArrowRight: width + direction * KEY_STEP,
			Home: min,
			End: max
		};
		if (event.key in widths) {
			event.preventDefault();
			onResize(widths[event.key]);
		}
	}
</script>

<!--
	On the left or right edge of a header cell, which has to be positioned. Wider than its visible line, so it is easy to grab.
	A focusable separator is the ARIA pattern for a resize handle, the arrow keys change the width. Svelte does not know
	that a focusable separator is interactive.
-->
<!-- svelte-ignore a11y_no_noninteractive_tabindex, a11y_no_noninteractive_element_interactions -->
<div
	role="separator"
	aria-orientation="vertical"
	aria-label={`${edge === 'left' ? 'Linken' : 'Rechten'} Rand von ${label} verschieben`}
	aria-valuenow={width}
	aria-valuemin={min}
	aria-valuemax={max}
	tabindex="0"
	title="Ziehen, um die Breite zu ändern. Doppelklick setzt sie zurück."
	class={[
		'group/resize absolute inset-y-0 z-10 flex w-3 cursor-col-resize touch-none justify-center outline-none select-none',
		edge === 'left' ? '-left-1.5' : '-right-1.5'
	]}
	onpointerdown={handlePointerDown}
	onpointermove={handlePointerMove}
	onpointerup={handlePointerUp}
	onpointercancel={handlePointerUp}
	ondblclick={() => onResize(defaultWidth)}
	onkeydown={handleKeydown}
>
	<div
		class="h-full w-0.5 bg-transparent transition-colors group-hover/resize:bg-primary/50 group-focus-visible/resize:bg-primary group-active/resize:bg-primary"
	></div>
</div>
