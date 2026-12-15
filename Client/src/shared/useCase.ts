// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { createContext, useContext } from 'react'

/**
 * The use case the app works in: one of those assigned to BACtwin, chosen in the header (or the only one).
 * Every request about the graph names it; query keys end with it.
 */
export const UseCaseContext = createContext('')

export const useUseCase = () => useContext(UseCaseContext)
