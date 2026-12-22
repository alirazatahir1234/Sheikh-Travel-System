import { FormBuilder } from '@angular/forms';
import { PlatformService } from '../../../core/services/platform.service';
import { UserService } from '../../../core/services/user.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { DepartmentListComponent } from './department-list.component';

describe('DepartmentListComponent avatar initials', () => {
  const component = new DepartmentListComponent(
    new FormBuilder(),
    {} as PlatformService,
    {} as UserService,
    {} as UiToastService);

  it('tells one-word departments with the same first letter apart', () => {
    expect(component.initials('Finance')).toBe('FI');
    expect(component.initials('Fleet')).toBe('FL');
  });

  it('uses the first letters of the first two words', () => {
    expect(component.initials('Human Resources')).toBe('HR');
    expect(component.initials('customer support desk')).toBe('CS');
  });

  it('ignores extra spaces and copes with one letter or no name', () => {
    expect(component.initials('  Finance  ')).toBe('FI');
    expect(component.initials(' Fleet   Operations ')).toBe('FO');
    expect(component.initials('X')).toBe('X');
    expect(component.initials('   ')).toBe('?');
    expect(component.initials('')).toBe('?');
  });
});
