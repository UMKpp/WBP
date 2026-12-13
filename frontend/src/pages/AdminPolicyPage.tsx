import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import { z } from 'zod'
import { AdminField, wholeNumber } from '../components/AdminUi'
import { validateForm } from '../components/AuthForm'
import { PageHeading } from '../components/BookingUi'
import { ErrorState, LoadingState } from '../components/States'
import { getPolicy, savePolicy } from '../services/adminApi'
import type { PolicySettings } from '../services/adminApi'
import { errorMessage } from '../services/apiClient'

const policySchema = z.object({
  maximumRoomBookingDurationInMinutes: wholeNumber(1),
  maximumDeskBookingDurationInMinutes: wholeNumber(1),
  maximumDaysAheadToBook: wholeNumber(1),
  maximumActiveBookings: wholeNumber(1),
  approvalCapacityThreshold: wholeNumber(0),
})
const fields = [
  ['maximumRoomBookingDurationInMinutes', 'Maximum room booking duration (minutes)'],
  ['maximumDeskBookingDurationInMinutes', 'Maximum desk booking duration (minutes)'],
  ['maximumDaysAheadToBook', 'Maximum advance booking (days)'],
  ['maximumActiveBookings', 'Maximum active bookings per user'],
  ['approvalCapacityThreshold', 'Room capacity threshold (people)'],
] as const

export function AdminPolicyPage() {
  const policy = useQuery({ queryKey: ['admin', 'policy'], queryFn: ({ signal }) => getPolicy(signal) })
  return <>
    <PageHeading title="Booking policy" />
    {policy.isPending && <LoadingState />}
    {policy.isError && <ErrorState message={errorMessage(policy.error)} retry={() => { void policy.refetch() }} />}
    {policy.data && <PolicyForm policy={policy.data} />}
  </>
}

function PolicyForm({ policy }: { policy: PolicySettings }) {
  const client = useQueryClient()
  const [saved, setSaved] = useState(false)
  type Fields = z.infer<typeof policySchema>
  const asFields = (values: PolicySettings) =>
    Object.fromEntries(fields.map(([key]) => [key, String(values[key])])) as Fields
  const { register, handleSubmit, reset, setError, formState: { errors } } = useForm<Fields>({ defaultValues: asFields(policy) })
  const save = useMutation({
    mutationFn: (values: Fields) => savePolicy(Object.fromEntries(fields.map(([key]) => [key, Number(values[key])])) as unknown as PolicySettings),
    onSuccess: updated => {
      client.setQueryData(['admin', 'policy'], updated)
      reset(asFields(updated))
      setSaved(true)
    },
  })
  return <form className="wbp-panel wbp-auth-panel p-3 p-md-4" noValidate onSubmit={handleSubmit(values => {
    setSaved(false)
    const valid = validateForm(policySchema, values, setError)
    if (valid && !save.isPending) save.mutate(valid)
  })}>
    {saved && <p className="alert alert-success" role="status">Booking policy saved.</p>}
    {save.isError && <ErrorState message={errorMessage(save.error)} />}
    {fields.map(([key, label]) => (
      <AdminField id={key} key={key} label={label} type="number" registration={register(key)} error={errors[key]?.message} />
    ))}
    <p className="form-text">Rooms above the capacity threshold require Manager approval.</p>
    <button type="submit" className="btn btn-primary" disabled={save.isPending}>Save policy</button>
  </form>
}
