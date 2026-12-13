<script lang="ts" module>
	import apiClient from '#lib/api/client.js';
	import type { LoadFunctionResult } from '#lib/api/data-loading.svelte.js';
	import type { components } from '#lib/api/schema.js';

	type BudgetProblem = components['schemas']['BudgetProblemDto'];
	type BudgetProblemType = components['schemas']['BudgetProblemType'];

	async function fetchProblems(
		accountingUnitKey: string,
		fiscalYearKey: string,
		key: string
	): LoadFunctionResult<BudgetProblem[]> {
		const { data, response } = await apiClient.GET('/api/manage-budgets/validate-budget', {
			params: { query: { accountingUnitKey, fiscalYearKey, key } }
		});
		if (response.ok && data) return { value: data.problems };
		if (response.status === 404) return { error: 'Den Haushaltsplan gibt es nicht mehr' };
		return { error: response };
	}

	/** Why a budget can't be approved, see ApproveBudgetTask in the backend */
	function problemText(problem: BudgetProblem): string {
		const potKeys = (problem.potKeys ?? []).map((key) => `T-${key}`).join(', ');
		const texts: Record<BudgetProblemType, string> = {
			ValidFromMissing: 'Es ist nicht angegeben, ab wann der Haushaltsplan gilt.',
			ValidFromInPast: 'Das Datum, ab dem der Haushaltsplan gilt, liegt in der Vergangenheit.',
			PotsWithoutName: `Diese Töpfe haben keinen Namen: ${potKeys}`,
			PotsWithReceiptsMissing: `Diese Töpfe haben Abrechnungen, fehlen aber im Haushaltsplan: ${potKeys}`,
			IncomeExpenditureMismatch: 'Die Einnahmen und die Ausgaben sind nicht gleich hoch.'
		};
		return texts[problem.type] ?? problem.message;
	}
</script>

<script lang="ts">
	import { toast } from 'svelte-sonner';
	import CircleAlertIcon from '@lucide/svelte/icons/circle-alert';
	import * as Alert from '#lib/components/ui/alert/index.js';
	import { Button } from '#lib/components/ui/button/index.js';
	import * as Dialog from '#lib/components/ui/dialog/index.js';
	import * as Field from '#lib/components/ui/field/index.js';
	import { Spinner } from '#lib/components/ui/spinner/index.js';
	import { Textarea } from '#lib/components/ui/textarea/index.js';
	import ErrorAlert from '#lib/components/ErrorAlert.svelte';
	import { useDataLoader } from '#lib/api/data-loading.svelte.js';
	import { isApiError } from '#lib/api/errors.js';
	import { emptyToNull } from '#lib/utils.js';

	interface Props {
		open: boolean;
		accountingUnitKey: string;
		fiscalYearKey: string;
		budgetKey: string;
		/** Called after the budget was approved, or when it turned out to be approved already */
		onApproved: () => void;
	}

	let { open = $bindable(), accountingUnitKey, fiscalYearKey, budgetKey, onApproved }: Props = $props();

	let comment = $state('');
	let approving = $state(false);
	const problemsLoader = useDataLoader(fetchProblems, 'Der Haushaltsplan konnte nicht geprüft werden');

	// Checks the saved budget every time the dialog opens, it may have changed in the meantime
	$effect(() => {
		if (open) void problemsLoader.load(accountingUnitKey, fiscalYearKey, budgetKey);
	});

	const problems = $derived(problemsLoader.loading ? undefined : problemsLoader.value);

	async function approve() {
		const failureText = 'Haushaltsplan konnte nicht beschlossen werden';
		approving = true;
		try {
			const { response, error } = await apiClient.POST('/api/manage-budgets/approve-budget', {
				params: { query: { accountingUnitKey, fiscalYearKey, key: budgetKey } },
				body: { approvalComment: emptyToNull(comment) }
			});

			if (response.ok) {
				toast.success('Haushaltsplan wurde beschlossen');
				open = false;
				onApproved();
			} else if (response.status === 422 && isApiError(error, 'BudgetNotApprovableError')) {
				// Changed since the check, the new problems are shown
				problemsLoader.reset(error.problems);
			} else if (response.status === 409) {
				toast.error('Der Haushaltsplan wurde bereits beschlossen');
				open = false;
				onApproved();
			} else if (response.status === 404) {
				toast.error('Den Haushaltsplan gibt es nicht mehr');
			} else {
				toast.error(`${failureText} (HTTP ${response.status})`);
			}
		} catch {
			toast.error(failureText);
		} finally {
			approving = false;
		}
	}
</script>

<Dialog.Root bind:open>
	<Dialog.Content>
		<Dialog.Header>
			<Dialog.Title>Haushaltsplan beschließen</Dialog.Title>
			<Dialog.Description>
				Ein beschlossener Haushaltsplan kann nicht mehr geändert oder gelöscht werden.
			</Dialog.Description>
		</Dialog.Header>

		{#if problemsLoader.error}
			<ErrorAlert
				message={problemsLoader.error}
				onRetry={() => void problemsLoader.load(accountingUnitKey, fiscalYearKey, budgetKey)}
			/>
		{:else if !problems}
			<div class="flex items-center gap-2 text-sm text-muted-foreground">
				<Spinner /> Haushaltsplan wird geprüft…
			</div>
		{:else if problems.length > 0}
			<Alert.Root variant="destructive">
				<CircleAlertIcon />
				<Alert.Title>Der Haushaltsplan kann noch nicht beschlossen werden</Alert.Title>
				<Alert.Description>
					<ul class="list-disc pl-4">
						{#each problems as problem (problem.type)}
							<li>{problemText(problem)}</li>
						{/each}
					</ul>
				</Alert.Description>
			</Alert.Root>
		{/if}

		<Field.Field>
			<Field.Label for="budget-approval-comment">
				Kommentar <span class="font-normal text-muted-foreground">(optional)</span>
			</Field.Label>
			<Textarea
				id="budget-approval-comment"
				bind:value={comment}
				placeholder="z. B. beschlossen in der Sitzung vom …"
				class="max-h-40 min-h-16"
			/>
		</Field.Field>

		<Dialog.Footer>
			<Dialog.Close>
				{#snippet child({ props })}
					<Button {...props} variant="outline">Abbrechen</Button>
				{/snippet}
			</Dialog.Close>
			<Button disabled={!problems || problems.length > 0 || approving} onclick={approve}>
				{#if approving}<Spinner />{/if}
				Beschließen
			</Button>
		</Dialog.Footer>
	</Dialog.Content>
</Dialog.Root>
