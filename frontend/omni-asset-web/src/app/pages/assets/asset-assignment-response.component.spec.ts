import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AssetService } from '../../services/api.services';
import { AssetAssignmentResponseComponent } from './asset-assignment-response.component';

describe('AssetAssignmentResponseComponent', () => {
  let assetService: jasmine.SpyObj<AssetService>;

  beforeEach(async () => {
    assetService = jasmine.createSpyObj<AssetService>('AssetService', ['confirmAssetAssignment']);
    assetService.confirmAssetAssignment.and.returnValue(of({ message: 'Assignment accepted.' }));

    await TestBed.configureTestingModule({
      imports: [AssetAssignmentResponseComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: {
              queryParamMap: {
                get: (name: string) => name === 'token' ? 'test-token' : 'accepted'
              }
            }
          }
        },
        { provide: AssetService, useValue: assetService }
      ]
    }).compileComponents();
  });

  it('does not consume the confirmation token until the user confirms', () => {
    const fixture = TestBed.createComponent(AssetAssignmentResponseComponent);
    fixture.detectChanges();

    expect(assetService.confirmAssetAssignment).not.toHaveBeenCalled();

    const button: HTMLButtonElement = fixture.nativeElement.querySelector('button');
    button.click();

    expect(assetService.confirmAssetAssignment).toHaveBeenCalledOnceWith('test-token', true);
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Assignment accepted.');
  });
});
