import { useEffect, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { getPolicy } from '../services/adminApi'

export function useBookingLimits() {
  const policy = useQuery({ queryKey: ['admin', 'policy'], queryFn: ({ signal }) => getPolicy(signal) })
  const [now, setNow] = useState(Date.now)

  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 1000)
    return () => window.clearInterval(timer)
  }, [])

  return { policy, now }
}
