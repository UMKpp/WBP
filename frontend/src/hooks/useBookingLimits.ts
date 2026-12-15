import { useEffect, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { getPolicy } from '../services/adminApi'
import { millisecondsPerMinute } from '../services/bookingDates'

export function useBookingLimits() {
  const policy = useQuery({ queryKey: ['admin', 'policy'], queryFn: ({ signal }) => getPolicy(signal) })
  const [now, setNow] = useState(Date.now)

  useEffect(() => {
    let timer: number
    function updateClock() {
      const currentTime = Date.now()
      setNow(currentTime)
      timer = window.setTimeout(updateClock, millisecondsPerMinute - currentTime % millisecondsPerMinute + 1)
    }
    updateClock()
    return () => window.clearTimeout(timer)
  }, [])

  return { policy, now }
}
