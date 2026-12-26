<script lang="ts" module>
	/** A pot that can be chosen, by its key */
	export interface SelectablePot {
		key: string;
		name?: string | null;
	}

	/** Pots under a common heading, e.g. the pots of a group of the budget */
	export interface SelectablePotGroup {
		/** Unique among the groups */
		id: string;
		heading?: string;
		pots: SelectablePot[];
	}
</script>

<script lang="ts">
	import ChevronsUpDownIcon from '@lucide/svelte/icons/chevrons-up-down';
	import { computeCommandScore } from 'bits-ui';
	import { Button } from '#lib/components/ui/button/index.js';
	import * as Command from '#lib/components/ui/command/index.js';
	import * as Popover from '#lib/components/ui/popover/index.js';
	import { formatPot, formatPotKey } from '#lib/texts/budget-pots.js';
	import { cn } from '#lib/type-utils.js';

	/** Value of the option for no pot in the list, never a pot key as those have no "-" */
	const NONE_ITEM = '-none-';

	interface Props {
		/** Id of the trigger, so a label can point to it */
		id?: string;
		/** Key of the chosen pot, empty while none is chosen */
		value: string;
		/** The pots that can be chosen, by their groups */
		groups: SelectablePotGroup[];
		/** A pot that is not part of the groups, e.g. the one of a receipt that is missing in the current budget */
		otherPot?: SelectablePot;
		/** Adds an option at the top to choose no pot, e.g. "Nicht gedeckelt" */
		noneLabel?: string;
		/** Shown while no pot is chosen */
		placeholder?: string;
		/**
		 * Numbers of the pots by key, shown in front of them and searchable. Without, the pots of the groups are numbered
		 * from 1 in their order.
		 */
		indexByKey?: Map<string, number>;
		/** Shows only the key of the chosen pot, for narrow places like a table cell */
		keyOnly?: boolean;
		invalid?: boolean;
		/** Classes of the trigger */
		class?: string;
		title?: string;
		'aria-label'?: string;
		/** Called with the key of the chosen pot, empty for no pot */
		onChange: (key: string) => void;
	}

	let {
		id,
		value,
		groups,
		otherPot,
		noneLabel,
		indexByKey: givenIndexByKey,
		placeholder = 'Topf wählen',
		keyOnly = false,
		invalid = false,
		class: className,
		title,
		'aria-label': ariaLabel,
		onChange
	}: Props = $props();

	let open = $state(false);
	let searchInput = $state<HTMLInputElement | null>(null);

	/**
	 * The search gets the focus without scrolling: the popover is not positioned yet when it opens, the browser would
	 * scroll to where it is at that moment, e.g. the start of a long table.
	 */
	function focusSearch(event: Event) {
		event.preventDefault();
		searchInput?.focus({ preventScroll: true });
	}

	const shownGroups = $derived([
		...(otherPot ? [{ id: 'other', heading: 'Nicht im aktuellen Haushaltsplan', pots: [otherPot] }] : []),
		...groups.filter((group) => group.pots.length > 0)
	]);
	/** A key that is no pot (anymore) is still shown, by its key */
	const selected = $derived(
		value ? (shownGroups.flatMap((group) => group.pots).find((pot) => pot.key === value) ?? { key: value }) : undefined
	);

	/**
	 * Running number of the pots of the groups, starting at 1, so a pot can be found by typing it. The other pot is not
	 * part of the groups and has none.
	 */
	const indexByKey = $derived(
		givenIndexByKey ?? new Map(groups.flatMap((group) => group.pots).map((pot, index) => [pot.key, index + 1]))
	);

	/**
	 * A number finds the pots whose index starts with it, the exact one first, e.g. "1" finds 1 and 10 to 19. Other
	 * searches go through key and name as usual.
	 */
	function filter(key: string, search: string, keywords?: string[]): number {
		const term = search.trim();
		if (key === NONE_ITEM) return term ? 0 : 1;
		if (/^\d+$/.test(term)) {
			const index = String(indexByKey.get(key) ?? '');
			return index === term ? 1 : index.startsWith(term) ? 0.5 : 0;
		}
		return computeCommandScore(key, term, keywords);
	}

	function select(key: string) {
		onChange(key);
		open = false;
	}
</script>

<!-- Searches the pots by number, key and name, a budget can have many of them -->
<Popover.Root bind:open>
	<Popover.Trigger>
		{#snippet child({ props })}
			<Button
				{...props}
				{id}
				{title}
				variant="outline"
				role="combobox"
				aria-label={ariaLabel}
				aria-invalid={invalid || undefined}
				class={cn('w-full justify-between font-normal', className)}
			>
				<span class={cn('truncate', !selected && 'text-muted-foreground')}>
					{#if !selected}
						{placeholder}
					{:else if keyOnly}
						<span class="font-mono">{formatPotKey(selected.key)}</span>
					{:else}
						{#if indexByKey.has(selected.key)}
							<span class="text-muted-foreground tabular-nums">{indexByKey.get(selected.key)}.</span>
						{/if}
						{formatPot(selected)}
					{/if}
				</span>
				<ChevronsUpDownIcon class="opacity-50" />
			</Button>
		{/snippet}
	</Popover.Trigger>
	<Popover.Content class="w-(--bits-popover-anchor-width) min-w-64 p-0" align="start" onOpenAutoFocus={focusSearch}>
		<!--
			Without disableInitialScroll, the list scrolls its first item into view while the popover is not positioned yet,
			which scrolls the page to its top
		-->
		<Command.Root {filter} disableInitialScroll>
			<Command.Input bind:ref={searchInput} placeholder="Nummer, Schlüssel oder Name suchen" aria-label="Topf suchen" />
			<Command.List>
				<Command.Empty>
					{shownGroups.length === 0 ? 'Es gibt keine Töpfe zur Auswahl' : 'Kein Topf gefunden'}
				</Command.Empty>
				{#if noneLabel}
					<Command.Group value="none">
						<Command.Item value={NONE_ITEM} data-checked={!value} onSelect={() => select('')}>
							<span class="text-muted-foreground">{noneLabel}</span>
						</Command.Item>
					</Command.Group>
				{/if}
				{#each shownGroups as group (group.id)}
					<Command.Group heading={group.heading} value={group.id}>
						{#each group.pots as pot (pot.key)}
							<Command.Item
								value={pot.key}
								keywords={[formatPotKey(pot.key), pot.name ?? '']}
								data-checked={pot.key === value}
								onSelect={() => select(pot.key)}
							>
								<!-- Fixed width, so the keys of one- and two-digit numbers line up -->
								<span class="w-6 shrink-0 text-right text-muted-foreground tabular-nums">
									{#if indexByKey.has(pot.key)}{indexByKey.get(pot.key)}.{/if}
								</span>
								<!-- The key stays on one line (it would break at the "-" of its prefix), only the name is cut off -->
								<span class="shrink-0 font-mono whitespace-nowrap text-muted-foreground">{formatPotKey(pot.key)}</span>
								<span class="min-w-0 truncate">{pot.name}</span>
							</Command.Item>
						{/each}
					</Command.Group>
				{/each}
			</Command.List>
		</Command.Root>
	</Popover.Content>
</Popover.Root>
