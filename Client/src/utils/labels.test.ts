// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { describe, expect, it } from 'vitest'
import { bacnetAddress, bacnetAddressShort, className, dataPointCount, elementName, objectTypeLabel, objectTypeName, placeName, shortText } from './labels'

describe('labels', () => {
  it('names IFC classes in German', () => {
    expect(className('IfcSpace')).toBe('Raum')
    expect(className('IfcBuildingStorey')).toBe('Geschoss')
    expect(className('https://identifier.buildingsmart.org/uri/buildingsmart/ifc/4.3/class/IfcDoor')).toBe('Tür')
    expect(className('IfcUnitaryEquipmentAIRHANDLER')).toBe('Lüftungsgerät')
    expect(className('IfcFanAXIAL')).toBe('Ventilator')
    expect(className('IfcSomethingNew')).toBe('SomethingNew')
    expect(className('BACtwinDataPoint')).toBe('BACtwinDataPoint')
    expect(className(null)).toBe('')
  })

  it('calls building objects as people do', () => {
    expect(placeName('IfcSpace', '1')).toBe('Raum 1')
    expect(placeName('IfcSpace', 'Raum 2.14')).toBe('Raum 2.14')
    expect(placeName('IfcBuildingStorey', 'Ebene 0')).toBe('Ebene 0')
    expect(placeName('IfcBuildingStorey', '1')).toBe('Geschoss 1')
    expect(placeName('IfcBuilding', 'ekkodale Headquarter')).toBe('ekkodale Headquarter')
    expect(placeName('IfcUnitaryEquipment', 'Lüftungsgerät:RLT 1:2449829')).toBe('Lüftungsgerät · RLT 1')
    expect(placeName('IfcSpace', null)).toBe('Raum')
  })

  it('drops the element id of the authoring tool', () => {
    expect(elementName('TU DF 1 - Haustüre:DL - 900 x 2175:2449829')).toBe('TU DF 1 - Haustüre · DL - 900 x 2175')
    expect(elementName('Tür:Tür:12')).toBe('Tür')
    expect(elementName('Pumpe P1')).toBe('Pumpe P1')
    expect(elementName(null)).toBe('')
  })

  it('shortens AMEV texts to their core', () => {
    expect(shortText('Raum (Schalenmodell)')).toBe('Raum')
    expect(shortText('Warm (Hot) (empfohlen z.B. %%V, %%I)')).toBe('Warm')
    expect(shortText('Position schaltend, Endschalter')).toBe('Position schaltend, Endschalter')
    expect(shortText('(nur Klammer)')).toBe('(nur Klammer)')
    expect(shortText(null)).toBe('')
  })

  it('writes BACnet addresses in words and in short', () => {
    const address = { objectType: 'AI', objectInstance: 4, deviceInstance: 1001 }
    expect(bacnetAddress(address)).toBe('Analogeingang 4 · Automationsstation 1001')
    expect(bacnetAddress({ objectType: null, objectInstance: null, deviceInstance: null })).toBe('Objekt ?')
    expect(bacnetAddress({ objectType: 'XY', objectInstance: '7', deviceInstance: '1100' })).toBe('XY 7 · Automationsstation 1100')
    expect(bacnetAddressShort(address)).toBe('AI:4 @ Device 1001')
    expect(objectTypeName('TL')).toBe('Datenaufzeichnung')
    expect(objectTypeLabel('BI')).toBe('BI – Binäreingang')
    expect(objectTypeLabel('XY')).toBe('XY')
  })

  it('counts data points', () => {
    expect(dataPointCount(1)).toBe('1 Datenpunkt')
    expect(dataPointCount(3)).toBe('3 Datenpunkte')
  })
})
