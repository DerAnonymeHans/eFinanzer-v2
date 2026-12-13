<script lang="ts">
	import { toast } from 'svelte-sonner';
	import UndoIcon from '@lucide/svelte/icons/undo-2';
	import { Button } from '#lib/components/ui/button/index.js';
	import { confirm } from '#lib/components/confirm-dialog/confirmDialog.svelte.js';
	import apiClient from '#lib/api/client.js';
	import type { Budget } from '#lib/api/types.js';

	interface Props {
		accountingUnitKey: string;
		budget: Budget;
		/** Called after the approval was withdrawn, or when it turned out to be withdrawn already */
		onUnapproved: () => void;
	}

	let { accountingUnitKey, budget, onUnapproved }: Props = $props();

	function confirmUnapprove() {
		const name = budget.title?.trim() || budget.key;
		const { fiscalYearKey, key } = budget;
		confirm({
			title: `Beschluss von „${name}“ aufheben?`,
			description:
				'Der Haushaltsplan wird wieder zum Entwurf und kann geändert werden. Bis er erneut beschlossen ist, gilt er nicht mehr als aktueller Haushaltsplan.',
			confirmText: 'Beschluss aufheben',
			destructive: true,
			onConfirm: async () => {
				const failureText = 'Beschluss konnte nicht aufgehoben werden';
				try {
					const { response } = await apiClient.POST('/api/manage-budgets/unapprove-budget', {
						params: { query: { accountingUnitKey, fiscalYearKey, key } }
					});
					if (response.ok) {
						toast.success(`Beschluss von „${name}“ wurde aufgehoben`);
						onUnapproved();
					} else if (response.status === 409) {
						toast.error('Der Haushaltsplan ist bereits ein Entwurf');
						onUnapproved();
					} else if (response.status === 404) {
						toast.error('Den Haushaltsplan gibt es nicht mehr');
					} else {
						toast.error(`${failureText} (HTTP ${response.status})`);
					}
				} catch {
					toast.error(failureText);
				}
			}
		});
	}
</script>

<Button variant="outline" size="sm" onclick={confirmUnapprove}>
	<UndoIcon />
	Beschluss aufheben
</Button>
